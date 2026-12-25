import { useCallback, useContext, useEffect, useRef, useState } from 'react';
import type { CoreError, HistoryChoice, SetupPost } from '../answer.ts';
import { useHistory, type HistoryCalls } from '../useHistory.ts';
import { HistoryQuestion } from './HistoryQuestion.tsx';
import { SeedCard } from './HistoryPanel.tsx';
import { doneRows, featuredName, forWhom, found, proofLine, scenarios, stepCount, steps, waitingWords, type StepId } from '../setup.ts';
import type { SetupView } from '../state.ts';
import { SIM, toolNames, toolOf, toolsOf, withRole } from '../tools.ts';
import { AddApp, type AppCalls } from './AddApp.tsx';
import { ToolTile } from './ToolTile.tsx';
import { YourApps } from './YourApps.tsx';
import { hasPlan, isAirline, isOnline, scenarioName } from '../viewModel.ts';
import { PopupsContext, usePopups } from '../usePopups.ts';
import { BAD_VATSIM_ID, isVatsimId } from '../vatsimId.ts';
import { Banner } from './Banner.tsx';
import { Mark } from './Mark.tsx';
import { FindHelp } from './FindHelp.tsx';
import { PIN } from '../findHelp.ts';
import { BookForMe } from './SwitchRow.tsx';
import { Icon } from './Icon.tsx';
import { LockContext } from './LockButton.tsx';
import { PcCard } from './PcOnly.tsx';
import { PinField, checkNew, wordsOf } from './PinFields.tsx';

type Step = 'welcome' | StepId | 'done';

export interface SetupCalls {
  setup: () => Promise<SetupView>;
  postSetup: (version: string, ...post: SetupPost) => Promise<SetupView>;
}

/**
 * The setup as last answered, and what a refused or lost call said. `onAnswer` runs when a later answer arrives,
 * with the view held until then; `sent` is the post it answers, and `refused` says the page asked again after it.
 */
export function useSetup({ setup, postSetup }: SetupCalls, onAnswer?: (before: SetupView, next: SetupView, sent: SetupPost, refused: boolean) => void) {
  const [view, setView] = useState<SetupView | null>(null);
  // The latest answer, not the rendered one: one press can post twice.
  const held = useRef<SetupView | null>(null);
  const show = useCallback((next: SetupView) => {
    // The program takes the tablet for the PC: here the page itself leaves the pilot's apps to the PC.
    if (__TABLET__ && next.apps) next = { ...next, apps: { ...next.apps, canChange: false } };
    held.current = next;
    setView(next);
  }, []);
  const [problem, setProblem] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    let left = false;
    setup().then((v) => { if (!left) show(v); }, (e: Error) => { if (!left) setProblem(e.message); });
    return () => { left = true; };
  }, [setup, show]);
  // Open while the core asks what happens to the imported history. `turnedDown` is of the latest post.
  const [asking, setAsking] = useState<((choice: HistoryChoice | null) => void) | null>(null);
  const turnedDown = useRef(false);
  /** The post, and once more with the pilot's answer when the core asks first; null when the change was turned down. */
  const send = async (version: string, what: SetupPost) => {
    turnedDown.current = false;
    try {
      return await postSetup(version, ...what);
    } catch (e) {
      if ((e as CoreError).code !== 'history-question') throw e;
    }
    const choice = await new Promise<HistoryChoice | null>((resolve) => setAsking(() => resolve));
    setAsking(null);
    if (choice === null) {
      turnedDown.current = true;
      return null;
    }
    const [step, body] = what;
    return postSetup(version, ...([step, { ...body, history: choice }] as SetupPost));
  };
  const write = async (refused: (words: string) => void, what: SetupPost): Promise<SetupView | null> => {
    const version = held.current?.version;
    if (version === undefined) return null;
    const answered = (next: SetupView, refused: boolean) => {
      onAnswer?.(held.current!, next, what, refused);
      show(next);
    };
    setBusy(true);
    setProblem(null);
    try {
      const next = await send(version, what);
      if (next) answered(next, false);
      return next;
    } catch (e) {
      refused((e as Error).message);
      // A refused write can mean the page shows a setup the core has since read: it asks again.
      await setup().then((v) => answered(v, true), () => {});
      return null;
    }
  };
  // One change at a time: one made while another is saved waits for it, and is sent with the version that one gave.
  const last = useRef<Promise<SetupView | null> | null>(null);
  const queue = (refused: (words: string) => void, what: SetupPost): Promise<SetupView | null> => {
    const next = () => write(refused, what);
    const mine = last.current ? last.current.then(next, next) : next();
    last.current = mine;
    void mine.finally(() => {
      if (last.current !== mine) return;
      last.current = null;
      setBusy(false);
    });
    return mine;
  };
  const post = (...what: SetupPost) => queue(setProblem, what);
  /** The same post, whose refusal is told where the press stands and not as the page's problem. */
  const postTelling = (refused: (words: string) => void, ...what: SetupPost) => queue(refused, what);
  // A look for apps takes a while and writes nothing: the page stays usable, and only the apps are taken from its answer.
  const [looking, setLooking] = useState(false);
  const scan = async () => {
    const version = held.current?.version;
    if (version === undefined) return;
    setLooking(true);
    setProblem(null);
    try {
      const next = await postSetup(version, 'apps/scan');
      show({ ...held.current!, apps: next.apps });
    } catch (e) {
      setProblem((e as Error).message);
    }
    setLooking(false);
  };
  /** The apps as the core has them now, read without asking it to change or look for anything. */
  const readApps = async () => {
    const next = await setup();
    if (held.current) show({ ...held.current, apps: next.apps });
  };
  const again = () => setup().then(show, (e: Error) => setProblem(e.message));
  const question = asking && <HistoryQuestion answer={asking} />;
  return { view, problem, busy, post, postTelling, again, looking, scan, readApps, question, turnedDown };
}

function Tiles({ ids }: { ids: string[] }) {
  return (
    <span className="wp-icon-tiles" aria-hidden="true">
      {ids.map((id) => (
        <ToolTile id={id} size="xs" key={id} />
      ))}
    </span>
  );
}

function Progress({ picked, current }: { picked: string[]; current: StepId }) {
  const { count, next } = stepCount(picked, current);
  const all = steps(picked);
  const at = all.findIndex((s) => s.id === current);
  return (
    <div className="wp-wizard__progress">
      <p className="wp-wizard__count"><b>{count}</b> {next}</p>
      <ol className="wp-steps" aria-label="Setup">
        {all.map((step, i) => (
          <li className="wp-step" data-state={i < at ? 'done' : i === at ? 'current' : 'upcoming'} aria-current={i === at ? 'step' : undefined} key={step.id}>
            <span className="wp-step__bar" />
            <span className="wp-step__label">{step.name}</span>
          </li>
        ))}
      </ol>
    </div>
  );
}

function Page({ tight, wide, problem, onLater, back, next, dialog, children }: {
  tight?: boolean; wide?: boolean; problem: string | null; onLater?: () => void; back?: () => void;
  next: { label: string; go: () => void; disabled: boolean; icon?: string }; dialog?: React.ReactNode; children: React.ReactNode;
}) {
  // Here, so that every step has them: a `Select` opens, and a dialog leaves the rest inert.
  const app = useRef<HTMLDivElement>(null);
  const { popups } = usePopups(app, !!dialog, false, { pinned: false, hide: () => {} });
  return (
    <PopupsContext.Provider value={popups}>
    <div className="wp-wizard" ref={app}>
      <header className="wp-wizard__head">
        <span className="wp-wizard__brand">
          <span className="wp-nav-rail__mark" aria-hidden="true"><Mark /></span>wayPoint
        </span>
        {onLater && (
          <a className="wp-button wp-button--ghost wp-button--sm" href="#" onClick={(e) => { e.preventDefault(); onLater(); }}>Finish later</a>
        )}
      </header>
      <main className={tight ? 'wp-wizard__body wp-wizard__body--tight' : 'wp-wizard__body'}>
        <div className={wide ? 'wp-wizard__column wp-wizard__column--wide' : 'wp-wizard__column'}>
          {problem && <Banner banners={[{ tone: 'needs-you', icon: 'needs-you', title: problem, body: '' }]} />}
          {children}
        </div>
      </main>
      <footer className="wp-wizard__actions">
        <div className={wide ? 'wp-wizard__actions-inner wp-wizard__actions-inner--wide' : 'wp-wizard__actions-inner'}>
          {back ? <a className="wp-button" href="#" onClick={(e) => { e.preventDefault(); back(); }}><Icon name="arrow-left" />Back</a> : <span />}
          <button type="button" className="wp-button wp-button--primary wp-button--lg" disabled={next.disabled} onClick={next.go}>
            {next.icon && <Icon name={next.icon} />}{next.label}
          </button>
        </div>
      </footer>
      {dialog}
    </div>
    </PopupsContext.Provider>
  );
}

/** The history's card on the last step; it asks the core when it appears, after the ID was saved. */
function FirstRunHistory(calls: HistoryCalls) {
  return <SeedCard history={useHistory(calls)} compact />;
}

/** The stored ticks behind the found step; null while tools were never chosen. */
const storedTicks = (view: SetupView) => (view.toolsChosen ? view.tools.filter((t) => t.ticked).map((t) => t.id).join() : null);

export function FirstRun({ appChoices, browseApp, history, readHistory, bringIn, dropHistory, removeHistory, ...calls }: SetupCalls & AppCalls & HistoryCalls) {
  const historyCalls = { history, readHistory, bringIn, dropHistory, removeHistory };
  // A draft is dropped once it is accepted, or when another page has changed what is stored behind it: kept, it
  // would hide that, and later be posted over what the page never showed.
  const { view, problem, busy, post, looking, scan, question, turnedDown } = useSetup(calls, (before, next, sent, refused) => {
    const accepted = refused ? null : sent[0];
    if (accepted === 'scenarios' || before.scenarios.join() !== next.scenarios.join()) setPicked(null);
    if (accepted === 'tools' || storedTicks(before) !== storedTicks(next)) setTicked(null);
    // The VATSIM ID's draft is its own: it goes only when its own saved value has changed or was posted.
    if (accepted === 'vatsim' || accepted === 'vatsim/skip' || before.vatsimId !== next.vatsimId || before.vatsim !== next.vatsim) setCid(null);
    // So is the airline site's: the server normalises the address, so the draft is compared with the value it returns.
    if (accepted === 'airline' || accepted === 'airline/skip' || before.airlineSite !== next.airlineSite || before.airline !== next.airline) setSite(null);
    // A refused name stays: it is the pilot's own text, in view in the field on the step that was refused.
    if (refused && sent[0] === 'simbrief') return;
    if (accepted === 'simbrief/skip') setTyped(null);
    else if (sent[0] === 'simbrief') {
      // The field can be typed in during the read: that text stays while the stored name is still the posted one.
      const { value } = sent[1];
      setTyped((now) => (next.identifier !== value || now?.trim() === value ? null : now));
    } else if (before.identifier !== next.identifier || before.simbrief !== next.simbrief) setTyped(null);
  });
  const [step, setStep] = useState<Step>('welcome');
  const [picked, setPicked] = useState<string[] | null>(null);
  const [ticked, setTicked] = useState<string[] | null>(null);
  const [typed, setTyped] = useState<string | null>(null);
  const [cid, setCid] = useState<string | null>(null);
  const [site, setSite] = useState<string | null>(null);
  const [badCid, setBadCid] = useState(false);
  const { pinSet, pin: pinApi } = useContext(LockContext);
  const [newPin, setNewPin] = useState('');
  const [repeatPin, setRepeatPin] = useState('');
  const [pinError, setPinError] = useState<{ field: 'pin' | 'repeat'; text: string } | null>(null);
  const [pinBusy, setPinBusy] = useState(false);
  const [adding, setAdding] = useState(false);

  if (!view) {
    return (
      <Page problem={problem} next={{ label: 'Set up', go: () => {}, disabled: true }}>
        <div className="wp-wizard__welcome"><h1 className="wp-wizard__title" tabIndex={-1}>Welcome to wayPoint</h1></div>
      </Page>
    );
  }
  const chosen = picked ?? view.scenarios;
  const present = found(view).map((d) => d.id);
  const used = ticked ?? (view.toolsChosen ? view.tools.filter((t) => t.ticked).map((t) => t.id) : present);
  const value = typed ?? view.identifier ?? '';
  // The core keeps the name trimmed, so that is what is compared and sent.
  const name = value.trim();
  const unsaved = name !== '' && name !== view.identifier;
  const cidValue = cid ?? view.vatsimId ?? '';
  const id = cidValue.trim();
  const cidUnsaved = id !== '' && id !== view.vatsimId;
  const siteValue = site ?? view.airlineSite ?? '';
  const siteUnsaved = siteValue.trim() !== '' && siteValue.trim() !== view.airlineSite;
  const order = [...steps(chosen).map((s) => s.id), 'done' as const];
  // Another page can drop the scenario the identifier step is for.
  const shown: Step = step === 'identifiers' && !order.includes(step) ? 'found' : step;
  const after = (current: StepId) => order[order.indexOf(current) + 1];
  const before = (current: StepId | 'done'): Step => order[order.indexOf(current) - 1] ?? 'welcome';
  // Whatever was chosen on this step is kept too.
  const keep = async () => {
    if (shown === 'scenarios') return post('scenarios', { scenarios: chosen });
    if (shown === 'found') return post('tools', { ticked: used });
    if (shown === 'identifiers') {
      // A bad ID is not taken; the name still is.
      let last = unsaved ? (await post('simbrief', { value: name, from: 'firstRun' })) ?? view : view;
      if (cidUnsaved && isOnlinePicked && isVatsimId(id)) {
        last = (await post('vatsim', { value: id })) ?? last;
        // Finish later does not go on over a change the pilot turned down.
        if (turnedDown.current) return null;
      }
      if (siteUnsaved && chosen.some(isAirline) && siteValue.trim()) last = (await post('airline', { value: siteValue.trim() })) ?? last;
      return last;
    }
    return view;
  };
  const isOnlinePicked = chosen.some(isOnline);
  const later = async () => {
    if (!busy && await keep()) await post('done', { later: true });
  };
  const common = { problem, onLater: () => void later(), dialog: question };

  if (shown === 'welcome') {
    const sim = view.detected.find((d) => d.id === 'msfs2024' && d.found);
    return (
      <Page {...common} next={{ label: 'Set up', go: () => setStep('scenarios'), disabled: busy }}>
        <div className="wp-wizard__welcome">
          <h1 className="wp-wizard__title" tabIndex={-1}>Welcome to wayPoint</h1>
          <p className="wp-wizard__lead">wayPoint carries your evening through your apps and asks you only for what only you can do.</p>
        </div>
        {sim && (
          <section className="wp-card wp-card--compact" aria-label="Sim">
            <div className="wp-list-row">
              <span className="wp-list-row__lead"><ToolTile id="msfs2024" icon="sim" tint="slate" /></span>
              <span className="wp-list-row__main">
                <span className="wp-list-row__title">MSFS 2024 {sim.via && <span className="wp-list-row__suffix">· {sim.via}</span>}</span>
                <span className="wp-benefit"><Icon name="plus" />{toolOf(SIM).benefit}</span>
              </span>
              <span />
              <span className="wp-list-row__trail"><span className="wp-state" data-state="running">Found</span></span>
            </div>
          </section>
        )}
        <p className="wp-wizard__count"><Icon name="timer" />4 short steps, about 2 min. Every one can wait.</p>
      </Page>
    );
  }

  if (shown === 'scenarios') {
    const go = async () => {
      if (await post('scenarios', { scenarios: chosen })) setStep(after('scenarios'));
    };
    return (
      <Page {...common} tight wide back={() => setStep('welcome')} next={{ label: 'Continue', go: () => void go(), disabled: busy }}>
        <Progress picked={chosen} current="scenarios" />
        <h1 className="wp-wizard__title" id="scenarios-title" tabIndex={-1}>Which scenarios will you fly?</h1>
        <div className="wp-flow-checks" role="group" aria-labelledby="scenarios-title">
          {scenarios.map((s) => (
            <button type="button" className="wp-flow-check" role="checkbox" aria-checked={chosen.includes(s.id)} key={s.id}
              onClick={() => setPicked(chosen.includes(s.id) ? chosen.filter((x) => x !== s.id) : scenarios.map((x) => x.id).filter((x) => x === s.id || chosen.includes(x)))}>
              <span className="wp-flow-check__head">
                <span className="wp-flow-check__name"><Icon name={s.icon} />{scenarioName(s.id)}</span>
                <span className="wp-flow-check__box" aria-hidden="true"><Icon name="check" /></span>
              </span>
              <span className="wp-flow-check__who">{s.who}</span>
              <Tiles ids={toolsOf(s.id)} />
              <span className="wp-visually-hidden">Tools: {toolNames(toolsOf(s.id))}. </span>
              <span className="wp-flow-check__needs"><Icon name="id-card" />{s.needs}</span>
            </button>
          ))}
        </div>
        <p className="wp-wizard__note"><Icon name="info" /><span>Pick any. wayPoint asks next only for what they need.</span></p>
      </Page>
    );
  }

  if (shown === 'found') {
    const go = async () => {
      if (await post('tools', { ticked: used })) setStep(after('found'));
    };
    return (
      <Page {...common} tight back={() => setStep(before('found'))} next={{ label: 'Continue', go: () => void go(), disabled: busy }}>
        <Progress picked={chosen} current="found" />
        <h1 className="wp-wizard__title" tabIndex={-1}>Found on this PC</h1>
        {__TABLET__ ? <PcCard label="Which of them you use" rows={[['app', 'Which of them you use']]} />
          : <p className="wp-wizard__lead">Nothing to grant and nothing to type. Untick what you don't use.</p>}
        <section className="wp-card wp-card--compact wp-list--dense">
          <header className="wp-card__header">
            <h2 className="wp-card__title" id="found-title">Nothing to grant ({present.length})</h2>
          </header>
          <div role="group" aria-labelledby="found-title">
            {found(view).map((d) => {
              const tool = toolOf(d.id);
              const on = used.includes(d.id);
              return (
                <label className="wp-list-row" key={d.id}>
                  <span className="wp-list-row__lead"><ToolTile id={d.id} size="sm" /></span>
                  <span className="wp-list-row__main">
                    <span className="wp-list-row__title">{tool.name} {d.via && <span className="wp-list-row__suffix">· {d.via}</span>}</span>
                    {tool.benefit && <span className="wp-benefit"><Icon name="plus" />{tool.benefit}</span>}
                  </span>
                  <span />
                  <span className="wp-list-row__trail">
                    {!__TABLET__ && <button type="button" className="wp-checkbox" role="checkbox" aria-checked={on} aria-label={`Use ${tool.name}`}
                      onClick={() => setTicked(on ? used.filter((x) => x !== d.id) : [...used, d.id])}>
                      <Icon name="check" className="wp-checkbox__check" /><Icon name="minus" className="wp-checkbox__mixed" />
                    </button>}
                  </span>
                </label>
              );
            })}
          </div>
        </section>
      </Page>
    );
  }

  if (shown === 'identifiers') {
    const proof = name === view.identifier ? proofLine(view) : null;
    const skip = async () => {
      if (!busy) await post('simbrief/skip');
    };
    // A changed value is saved and read once; the page stays for its proof line, and the next press moves on.
    const save = async () => (busy ? null : post('simbrief', { value: name, from: 'firstRun' }));
    const askCid = isOnlinePicked;
    const saveCid = async () => {
      if (busy || !cidUnsaved) return null;
      if (!isVatsimId(id)) {
        setBadCid(true);
        return null;
      }
      return post('vatsim', { value: id });
    };
    const askSite = chosen.some(isAirline);
    const saveSite = async () => (busy ? null : post('airline', { value: siteValue.trim() }));
    const go = async () => {
      if (askCid && cidUnsaved && !isVatsimId(id)) {
        setBadCid(true);
        return;
      }
      // A refused save stops here: the VATSIM ID is not posted behind it.
      if (unsaved && !(await save())) return;
      if (askCid && cidUnsaved && !(await saveCid())) return;
      // The server's refusal of an address is shown as it says it: nothing is checked here.
      if (askSite && siteUnsaved && !(await saveSite())) return;
      if (!unsaved && !(askCid && cidUnsaved) && !(askSite && siteUnsaved)) setStep(after('identifiers'));
    };
    const vatsim = toolOf(withRole('network'));
    const cidSkipped = view.vatsim === 'skipped' && cid === null;
    const airlineTool = toolOf(withRole('airline'));
    const siteSkipped = view.airline === 'skipped' && site === null;
    const forWhomOf = (needed: (id: string) => boolean) => forWhom(chosen.filter(needed));
    const waiting = (needed: (id: string) => boolean) => waitingWords(chosen.filter(needed));
    const count = 1 + (askCid ? 1 : 0) + (askSite ? 1 : 0);
    const tool = toolOf(withRole('planner'));
    const isSkipped = view.simbrief === 'skipped' && typed === null;
    return (
      <Page {...common} tight wide back={() => setStep(before('identifiers'))} next={{ label: 'Continue', go: () => void go(), disabled: busy }}>
        <Progress picked={chosen} current="identifiers" />
        <h1 className="wp-wizard__title" tabIndex={-1}>{['', 'One short value', 'Two short values', 'Three short values'][count]}</h1>
        <p className="wp-wizard__lead">One for each tool your scenarios read. wayPoint never asks for a password.</p>
        <div className="wp-setup-ids">
          <section className="wp-setup-id" data-state={isSkipped ? 'skipped' : 'saved'} aria-labelledby="id-simbrief">
            <ToolTile id="simbrief" />
            <div className="wp-setup-id__main">
              <h2 className="wp-setup-id__name" id="id-simbrief">SimBrief<small className="wp-setup-id__for">{forWhomOf(hasPlan)}</small></h2>
              <p className="wp-benefit"><Icon name="plus" />{tool.benefit}</p>
              <p className="wp-setup-id__where"><Icon name="search" />The name you sign in to SimBrief with, or the Pilot ID on its Account Settings page.</p>
            </div>
            <div className="wp-setup-id__field">
              {isSkipped ? (
                <>
                  <p className="wp-setup-id__skipped">
                    <Icon name="skipped" />
                    <span>Skipped. {waiting(hasPlan)} say Finish setup for this scenario. Add it any time in Settings, Plugins.</span>
                  </p>
                  <a className="wp-button wp-button--sm" href="#" onClick={(e) => { e.preventDefault(); setTyped(''); }}>Add it now</a>
                </>
              ) : (
                <>
                  <label className="wp-setup-id__label" htmlFor="id-simbrief-in">SimBrief name or pilot ID</label>
                  <div className="wp-field__row">
                    <input className="wp-input" id="id-simbrief-in" type="text" value={value} placeholder="your SimBrief name" autoComplete="off" spellCheck={false}
                      aria-describedby="id-simbrief-state" onChange={(e) => setTyped(e.target.value)}
                      onKeyDown={(e) => { if (e.key === 'Enter' && unsaved) void save(); }} />
                    <a className="wp-button wp-button--ghost" href="#" aria-label="Skip SimBrief" onClick={(e) => { e.preventDefault(); void skip(); }}>Skip</a>
                  </div>
                  <p className="wp-setup-id__state" id="id-simbrief-state" data-status={proof?.ok ? 'ok' : undefined}>
                    {proof?.ok && <Icon name="ok" />}
                    {proof?.text ?? (unsaved && view.identifier
                      ? `Saved now: ${view.identifier}. Continue replaces it.`
                      : 'wayPoint reads your latest plan once, to show it is yours. No password.')}
                  </p>
                  <FindHelp id={withRole('planner')} />
                </>
              )}
            </div>
          </section>
          {askCid && (
            <section className="wp-setup-id" data-state={cidSkipped ? 'skipped' : 'saved'} aria-labelledby="id-vatsim">
              <ToolTile id="vatsim" />
              <div className="wp-setup-id__main">
                <h2 className="wp-setup-id__name" id="id-vatsim">VATSIM<small className="wp-setup-id__for">{forWhomOf(isOnline)}</small></h2>
                <p className="wp-benefit"><Icon name="plus" />{vatsim.benefit}</p>
                <p className="wp-setup-id__where"><Icon name="search" />Your VATSIM ID is the number you sign in to VATSIM with.</p>
              </div>
              <div className="wp-setup-id__field">
                {cidSkipped ? (
                  <>
                    <p className="wp-setup-id__skipped">
                      <Icon name="skipped" />
                      <span>Skipped. {waiting(isOnline)} say Finish setup for this scenario. Add it any time in Settings, Plugins.</span>
                    </p>
                    <a className="wp-button wp-button--sm" href="#" onClick={(e) => { e.preventDefault(); setCid(''); }}>Add it now</a>
                  </>
                ) : (
                  <>
                    <label className="wp-setup-id__label" htmlFor="id-vatsim-in">VATSIM ID</label>
                    <div className="wp-field__row">
                      <input className="wp-input wp-input--mono" id="id-vatsim-in" type="text" inputMode="numeric" value={cidValue} placeholder="VATSIM ID"
                        autoComplete="off" spellCheck={false} aria-invalid={badCid || undefined}
                        aria-describedby={badCid ? 'id-vatsim-bad' : 'id-vatsim-state'}
                        onChange={(e) => { setBadCid(false); setCid(e.target.value); }}
                        onKeyDown={(e) => { if (e.key === 'Enter') void saveCid(); }} />
                      <a className="wp-button wp-button--ghost" href="#" aria-label="Skip VATSIM"
                        onClick={(e) => { e.preventDefault(); setBadCid(false); if (!busy) void post('vatsim/skip'); }}>Skip</a>
                    </div>
                    {badCid && <p className="wp-field__error" id="id-vatsim-bad">{BAD_VATSIM_ID}</p>}
                    <p className="wp-setup-id__state" id="id-vatsim-state">
                      <Icon name="info" />wayPoint reads public data for this ID. No password.
                    </p>
                    <FindHelp id={withRole('network')} />
                  </>
                )}
              </div>
            </section>
          )}
          {askSite && (
            <section className="wp-setup-id" data-state={siteSkipped ? 'skipped' : 'saved'} aria-labelledby="id-airline">
              <ToolTile id="vamsys" />
              <div className="wp-setup-id__main">
                <h2 className="wp-setup-id__name" id="id-airline">vAMSYS airline site<small className="wp-setup-id__for">{forWhomOf(isAirline)}</small></h2>
                <p className="wp-benefit"><Icon name="plus" />{airlineTool.benefit}</p>
                <p className="wp-setup-id__where"><Icon name="search" />Copy the address of your airline's site from the browser's address bar. If you fly for several airlines, wayPoint lists them here once you are signed in.</p>
              </div>
              <div className="wp-setup-id__field">
                {siteSkipped ? (
                  <>
                    <p className="wp-setup-id__skipped">
                      <Icon name="skipped" />
                      <span>Skipped. {waiting(isAirline)} say Finish setup for this scenario. Add it any time in Settings, Plugins.</span>
                    </p>
                    <a className="wp-button wp-button--sm" href="#" onClick={(e) => { e.preventDefault(); setSite(''); }}>Add it now</a>
                  </>
                ) : (
                  <>
                    <label className="wp-setup-id__label" htmlFor="id-airline-in">Airline site address</label>
                    <div className="wp-field__row">
                      <input className="wp-input" id="id-airline-in" type="text" value={siteValue} placeholder="https://" autoComplete="off" spellCheck={false}
                        aria-describedby="id-airline-state" onChange={(e) => setSite(e.target.value)}
                        onKeyDown={(e) => { if (e.key === 'Enter' && siteUnsaved) void saveSite(); }} />
                      <a className="wp-button wp-button--ghost" href="#" aria-label="Skip the airline site"
                        onClick={(e) => { e.preventDefault(); if (!busy) void post('airline/skip'); }}>Skip</a>
                    </div>
                    <p className="wp-setup-id__state" id="id-airline-state"><Icon name="info" />You sign in once, in wayPoint's window. wayPoint never sees your password.</p>
                    <BookForMe on={view.bookForMe === true} busy={busy} set={(on) => void post('airline/window', { on })} />
                    <FindHelp id={withRole('airline')} />
                  </>
                )}
              </div>
            </section>
          )}
        </div>
      </Page>
    );
  }

  if (shown === 'pin') {
    // A PIN is set only by an explicit press: an empty step with Continue is the same as Skip, and Finish later saves none.
    const skip = () => setStep('done');
    const go = async () => {
      if (pinSet) return skip();
      if (newPin === '' && repeatPin === '') return skip();
      const bad = checkNew(newPin, repeatPin);
      if (bad) return setPinError(bad);
      setPinBusy(true);
      try {
        await pinApi.set(newPin);
        setNewPin('');
        setRepeatPin('');
        setStep('done');
      } catch (e) {
        setPinError({ field: 'pin', text: wordsOf(e) });
      } finally {
        setPinBusy(false);
      }
    };
    return (
      <Page {...common} tight wide back={() => setStep(before('pin'))} next={{ label: 'Continue', go: () => void go(), disabled: busy || pinBusy }}>
        <Progress picked={chosen} current="pin" />
        <h1 className="wp-wizard__title" tabIndex={-1}>Protect wayPoint with a PIN</h1>
        {__TABLET__ ? <PcCard label="PIN" rows={[['lock', 'PIN']]} /> : pinSet ? (
          <p className="wp-wizard__lead">The PIN is on. Change it any time in Settings, under Phone and tablet.</p>
        ) : (
          <>
            <p className="wp-wizard__lead">Optional. With a PIN, wayPoint asks for it when it starts and after it locks.</p>
            <div className="wp-setup-id__field">
              <PinField id="first-pin" label="New PIN" help="4 to 8 digits." value={newPin} error={pinError?.field === 'pin' ? pinError.text : null} disabled={pinBusy}
                onChange={(v) => { setPinError(null); setNewPin(v); }} />
              <PinField id="first-pin-repeat" label="Repeat the PIN" value={repeatPin} error={pinError?.field === 'repeat' ? pinError.text : null} disabled={pinBusy}
                onChange={(v) => { setPinError(null); setRepeatPin(v); }} onEnter={() => void go()} />
              <a className="wp-button wp-button--ghost" href="#" aria-label="Skip the PIN" onClick={(e) => { e.preventDefault(); skip(); }}>Skip</a>
            </div>
            <FindHelp id={PIN} />
          </>
        )}
      </Page>
    );
  }

  const addDialog = adding && (
    <AddApp appChoices={appChoices} browseApp={browseApp} onClose={() => setAdding(false)}
      onPick={(app) => { setAdding(false); void post('apps/app', { id: app.id, on: true }); }} />
  );
  return (
    <Page problem={problem} tight wide dialog={question || addDialog} back={() => setStep(before('done'))}
      next={{ label: 'Start a flight', icon: 'arrow-right', go: () => void post('done', { later: false }), disabled: busy }}>
      <h1 className="wp-wizard__title" tabIndex={-1}>You are set</h1>
      <p className="wp-wizard__lead">wayPoint opens on Fly with {featuredName(view)} chosen. Pick your flight and press Dispatch.</p>
      <section className="wp-card wp-card--compact wp-list--dense" aria-label="Your setup">
        <div>
          {doneRows(view).map((row) => (
            <div className="wp-list-row" key={row.key}>
              <span className="wp-list-row__lead">
                {row.tool ? <ToolTile id={row.tool} size="sm" /> : <span className="wp-icon-tile wp-icon-tile--sm" data-tint={row.tint}><Icon name={row.icon} /></span>}
              </span>
              <span className="wp-list-row__main">
                <span className="wp-list-row__title">{row.title}</span>
                <span className="wp-list-row__meta">
                  {row.tiles ? <><span className="wp-visually-hidden">{row.meta}</span><Tiles ids={row.tiles} /></>
                    : row.skipped ? <><span className="wp-state" data-state="ask-skipped"><Icon name="skipped" />Skipped</span> {row.meta}</>
                      : <>{row.meta}{row.mono && <span className="wp-mono">{row.mono}</span>}</>}
                </span>
              </span>
              <span />
              <span className="wp-list-row__trail">
                {row.change && (
                  <a className="wp-button wp-button--ghost wp-button--sm" href="#" aria-label={`Change ${row.title}`}
                    onClick={(e) => { e.preventDefault(); setStep(row.change!); }}>Change</a>
                )}
              </span>
            </div>
          ))}
        </div>
      </section>
      {view.vatsim === 'saved' && <FirstRunHistory {...historyCalls} />}
      <p className="wp-wizard__note" data-note="flows">
        <Icon name="info" /><span>wayPoint books in vAMSYS and makes SimBrief plans when you press Dispatch, in windows of its own. You sign in there once. It then files the plan, starts your apps and connects. Switch any of it off in Flows.</span>
      </p>
      {__TABLET__ ? <PcCard label="Your apps" rows={[['app', 'Your apps']]} /> : <YourApps view={view} busy={busy} looking={looking} post={(...sent) => void post(...sent)} scan={() => void scan()} onAdd={() => setAdding(true)} />}
      {doneRows(view).some((row) => (row.key === 'vatsim' || row.key === 'airline') && row.skipped) && (
        <p className="wp-wizard__note">
          <Icon name="info" />
          <span>Nothing is missing for wayPoint itself. A scenario that needs the VATSIM ID or your airline's site says so on Fly and sends you to Settings, Plugins; it never asks for it there.</span>
        </p>
      )}
    </Page>
  );
}
