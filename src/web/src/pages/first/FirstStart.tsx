// The first start: one line with five stops, and one question at a time. Every answer goes out by the route the first run has always used,
// and the page goes on once the core has it. A PIN stands in its field only.
import { useContext, useEffect, useId, useRef, useState, type ReactNode } from 'react';
import { BookContext } from '../../book.ts';
import { LockContext } from '../../lockContext.ts';
import {
  appsOf, askedOf, booksIn, bookSays, follows, lastSays, proofOf, pinWrong, questionsOf, savedIn, savedNow, stopsOf, ticksOf, turned, usedWith, waysIn, waysOf, waysSay, whereOf, wrongIn, type FieldId, type Question,
} from '../../stage/first.ts';
import { CHECK_AGAIN, UNANSWERED } from '../../phrases.ts';
import type { Insights, SetupView } from '../../state.ts';
import { useTools } from '../../tools.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { PinField, type PinHandle } from '../../ui/form/PinField.tsx';
import { Row } from '../../ui/form/Row.tsx';
import { RowName } from '../../ui/form/rowName.ts';
import { Switch } from '../../ui/form/Switch.tsx';
import { TextField } from '../../ui/form/TextField.tsx';
import { atEdge } from '../../ui/lib/letters.ts';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import type { Outcome } from '../../wire/actions.ts';
import { Apps, appKey, Rows } from '../flows/Steps.tsx';
import { useApps } from '../flows/useApps.tsx';
import { Head } from '../Frame.tsx';
import { History } from '../logbook/History.tsx';
import type { PageProps } from '../registry.ts';
import { HistoryQuestion } from '../settings/HistoryQuestion.tsx';
import { useHeld, type Held } from '../settings/useHeld.ts';
import { Stops } from './Stops.tsx';

type Send = Parameters<Held['save']>[1];
/** What was typed or picked, over what was saved then. Another page's change of that takes it away; a refusal does not. */
interface Draft<What> { now: What; over: string; kept?: boolean }
/** Said under the refusal of an entry that Finish later can't save. */
const STAYS = "That entry can't be saved. Correct it or clear the field, then press Finish later.";
/** The core refused what was typed, and not the request, its version or the saving: only that is the pilot's to correct. */
const refusesEntry = (code: string) => code.startsWith('bad-') && code !== 'bad-request';
const DONE = 'first-done', BOOK = 'first-book', PIN = 'first-pin', DIGITS = 8;
const keys = { label: 'Keys for the PIN', clear: 'Clear', back: 'Delete' };
const fieldOf = (q: Question): FieldId | null => (q === 'name' || q === 'airline' || q === 'planner' || q === 'network' ? q : null);

/** The past flights at the network. The offer is the Logbook's own. */
function PastFlights({ lost, actions, onId }: Pick<PageProps, 'lost' | 'actions'> & { onId: () => void }) {
  const book = useContext(BookContext)!, [view, setView] = useState<Pick<Insights, 'imported' | 'now'> | null>(null), { insights } = book;
  const read = () => insights().then(setView, () => setView((now) => now ?? { imported: null, now: '' }));
  useEffect(() => { void read(); }, []);
  return view && <History bare view={view} lost={lost} actions={actions} again={() => void read()} network={onId} history={book.history} />;
}

export default function FirstStart(props: PageProps) {
  // The tablet is another screen of this PC. What a phone leaves to the PC, it leaves too.
  const page: PageProps = __TABLET__ ? { ...props, place: 'device' } : props, { told, lost, nav, place, actions } = page, held = useHeld(page), send = actions.press;
  useTools();
  const [chosen, setAt] = useState<Question>('apps');
  // Why a save was refused stands at its own question alone. One that went while it was asked says it where the pilot lands.
  const SAVE = `first ${chosen}`, LEAVE = `${DONE} ${chosen}`;
  const { view, catalogue, problem, busy, said } = held, { pinSet } = useContext(LockContext), here = place === 'pc';
  const [open, setOpen] = useState<string | null>(null), [typed, setTyped] = useState<Partial<Record<FieldId, Draft<string>>>>({}), [picked, setPicked] = useState<Draft<string[]> | null>(null);
  const [wrong, setWrong] = useState<string | null>(null), [skips, setSkips] = useState(false), [badPin, setBadPin] = useState<ReturnType<typeof pinWrong>>(null);
  const pins = [useRef<PinHandle>(null), useRef<PinHandle>(null)], id = useId(), title = useRef<HTMLHeadingElement>(null), typing = useRef(false);
  /** Why Finish later has stayed at this question: each reason is read once, and holds nobody up twice. */
  const read = useRef(new Set<string>());

  // Nobody has chosen yet: before the first change of an app the found ones are ticked, as Next does it. The first start takes no tick away by itself.
  const change: Held['save'] = (key, one) => held.save(key, async (now, history) => {
    if (now.view.toolsChosen) return one(now, history);
    const out = await send('first.save.tools', { version: now.view.version, ticked: ticksOf(now.view) });
    return out.end === 'done' ? one({ ...now, view: out.answer }, history) : out;
  });
  const apps = useApps({ page, held, seen: chosen === 'apps', onAdded: setOpen, save: change });

  // A question can go while it is asked: another page has changed the ways to fly.
  const all = view ? questionsOf(view) : [], at: Question = all.includes(chosen) ? chosen : chosen === 'history' ? 'network' : 'ways', field = fieldOf(at);
  const last = useRef(at);
  useEffect(() => {
    if (!view || last.current === at) return;
    last.current = at;
    title.current?.focus();
    document.querySelector('.wl-app-shell__page')!.scrollTop = 0;
  });
  // What was refused stands over what is saved now: only a later change of that takes it away.
  useEffect(() => {
    if (!view || busy.size) return;
    if (picked?.kept) setPicked({ now: picked.now, over: waysIn(view).join() });
    if (field && typed[field]?.kept) setTyped((now) => ({ ...now, [field]: { now: now[field]!.now, over: savedIn(view, field) } }));
  });
  const textOf = (now: SetupView, one: FieldId) => { const draft = typed[one], saved = savedIn(now, one); return draft && (draft.kept || draft.over === saved) ? draft.now : saved; };
  const waysNow = (now: SetupView) => (picked && (picked.kept || picked.over === waysIn(now).join()) ? picked.now : waysIn(now));

  // The field is drawn anew with what is saved: who saved it from the keyboard goes on in it.
  useEffect(() => {
    if (!typing.current || busy.size) return;
    typing.current = false;
    if (document.activeElement === document.body) document.querySelector<HTMLInputElement>('.wl-page-first .wl-text-field__input')?.focus();
  });

  const go = (to: Question) => { typing.current = false; read.current.clear(); setWrong(null); setBadPin(null); setOpen(null); setAt(to); };
  const goOn = (now: SetupView) => { const to = follows(now, at); if (to) go(to); };
  /** One change, and what became of it. The answer is there once the page has it. */
  const saved = async (key: string, one: Send): Promise<Outcome<unknown>> => {
    let out: Outcome<unknown> = { end: 'lost' };
    await held.save(key, async (now, history) => (out = await one(now, history)));
    return out;
  };
  const viewOf = (out: Outcome<unknown>) => (out.end === 'done' ? out.answer as SetupView : null);
  const saveTools = () => saved(SAVE, ({ view: { version }, view: now }) => send('first.save.tools', { version, ticked: ticksOf(now) }));
  const saveWays = async (now: SetupView) => {
    const scenarios = waysNow(now), out = await saved(SAVE, ({ view: { version } }) => send('first.save.scenarios', { version, scenarios }));
    // Refused over what another page has saved: that is shown.
    if (out.end === 'done') setPicked(null);
    return out;
  };
  const saveField = async (one: FieldId, value: string) => {
    typing.current = !!document.activeElement?.matches('.wl-page-first .wl-text-field__input');
    const out = await saved(SAVE, ({ view: { version } }, history) => {
      switch (one) {
        case 'name': return send('first.save.name', { version, value });
        case 'airline': return send('first.save.airline', { version, value });
        case 'planner': return send('first.save.planner', { version, value });
        case 'network': return send('first.save.network', { version, value, history });
      }
    });
    setTyped((now) => ({ ...now, [one]: out.end === 'done' || !now[one] ? undefined : { ...now[one], kept: true } }));
    return out;
  };
  /** What was typed and is not saved. An emptied field takes only a name away: for the others there is Skip. */
  const unsaved = (now: SetupView, one: FieldId): string | null => { const text = textOf(now, one).trim(); return text === savedIn(now, one) || (!text && one !== 'name') ? null : text; };

  const forward = async () => {
    if (!view || works || lost) return;
    if (at === 'apps') { const now = view.toolsChosen ? view : viewOf(await saveTools()); if (now) goOn(now); return; }
    if (at === 'ways') { const now = viewOf(await saveWays(view)); if (now) goOn(now); return; }
    if (at === 'pin') return finish();
    const value = field && unsaved(view, field);
    if (!field || value === null) return goOn(view);
    const bad = wrongIn(field, value);
    setWrong(bad);
    if (bad) return;
    const now = viewOf(await saveField(field, value));
    // The planner's answer to a new name is read here first; the next press goes on.
    if (now && !(field === 'planner' && proofOf(now))) goOn(now);
  };
  const skip = async () => {
    if (!view || works || lost) return;
    if (at === 'pin') return end(false);
    if (!field || field === 'name') return goOn(view);
    setWrong(null);
    setSkips(true);
    const now = viewOf(await saved(SAVE, ({ view: { version } }, history) => (field === 'network' ? (history ? send('hist.question.skip', { version, history }) : send('acct.skip.network', { version }))
      : field === 'planner' ? send('acct.skip.planner', { version }) : send('acct.skip.airline', { version }))));
    setSkips(false);
    if (!now) return;
    setTyped((all) => ({ ...all, [field]: undefined }));
    goOn(now);
  };
  const end = (later: boolean) => void saved(LEAVE, ({ view: { version } }) => send('first.done', { version, later }));
  const finish = async () => {
    const [pin, repeat] = pins.map((one) => one.current?.read() ?? '');
    if (!pin && !repeat) return end(false);
    const bad = pinWrong(pin, repeat);
    setBadPin(bad);
    if (bad) return;
    const going = send('set.pin.set', { pin });
    await held.run(PIN, going);
    if ((await going).end !== 'done') return;
    pins.forEach((one) => one.current?.clear());
    end(false);
  };
  /** What stands at this question is kept too; a wrong entry, by the page or by the core, stays to be corrected or cleared. Whatever else the core answers is read first; the next press goes on. A PIN is set only by Done. */
  const later = async () => {
    if (!view || works || lost) return;
    if (at === 'apps' && !view.toolsChosen && !viewOf(await saveTools())) return;
    if (at === 'ways' && !viewOf(await saveWays(view))) return;
    const value = field && unsaved(view, field), bad = field && value !== null ? wrongIn(field, value) : null;
    // It would be gone without a word.
    setWrong(bad && `${bad} ${STAYS}`);
    if (bad) return;
    if (field && value !== null) {
      const out = await saveField(field, value);
      // Not over a change the pilot has taken back.
      if (out.end === 'refused' && out.code === 'history-question') return;
      if (out.end === 'refused' && refusesEntry(out.code)) return setWrong(`${out.says} ${STAYS}`);
      // Without a code nobody answered.
      if (out.end === 'refused' && out.code && !read.current.has(out.code)) return void read.current.add(out.code);
    }
    end(true);
  };

  const works = [SAVE, LEAVE, BOOK, PIN].some((key) => busy.has(key)), again = (what: 'setup' | 'plugins', press: 'set.read' | 'plg.read') => <Button kind="quiet" press={press} onPress={() => held.read(what)}>{CHECK_AGAIN}</Button>;
  const list = view && catalogue && at === 'apps' ? appsOf({ s: told, view, catalogue, lost, place, tablet: __TABLET__, open: apps.where }) : [];
  const asked = view && askedOf(at, view, { apps: list.length, list: catalogue ? 'read' : problem.plugins || lost ? 'failed' : 'reading', looking: apps.looking, pinSet, here });
  const texts = (lines: readonly string[]) => lines.map((text) => <p className="wl-page-first__text" key={text}>{text}</p>);
  const under = view && at === 'ways' ? waysSay(waysNow(view)) : asked?.under ?? [];
  const refused = said && (said.key === LEAVE || (said.key === SAVE && !field) || (said.key === BOOK && chosen === 'airline' && !field)) ? said.text : null;

  /** The switch of an app that is not ticked ticks it, and that of one that comes with the sim is the one of Plugins; every other one is that of Flows. */
  const turn: typeof apps.turn = (app, on) => (app.press === 'plg.use.app' ? void saved(appKey(app.id), ({ view: now }) => send('plg.use.app', { version: now.version, ticked: usedWith(now, app.id, on) }))
    : app.press === 'first.save.tools' ? void saved(appKey(app.id), ({ view: now }) => send('first.save.tools', { version: now.version, ticked: [...ticksOf(now), app.id] })) : apps.turn(app, on));

  const fields = (now: SetupView): ReactNode => {
    if (at === 'apps') {
      const half = Math.ceil(list.length / 2), side = (part: typeof list) => <Apps apps={part} held={held} open={open} onOpen={(app, to) => setOpen(to ? app : null)} onApp={turn} onPress={apps.press} />;
      return (
        <div data-v="first.found">
          {list.length > 0 && <div className="wl-page-first__apps">{side(list.slice(0, half))}{side(list.slice(half))}</div>}
          {apps.under}
        </div>
      );
    }
    if (at === 'ways') {
      const ways = waysNow(now), over = waysIn(now).join();
      return (
        <ul>{waysOf().map((way) => (
            <Row key={way.id} label={way.name} note={way.who} consequence={way.needs}><Switch on={ways.includes(way.id)} press="first.way" disabled={works} onPress={(on) => setPicked({ now: turned(ways, way.id, on), over })} /></Row>
          ))}</ul>
      );
    }
    if (at === 'history') return <PastFlights lost={lost} actions={actions} onId={() => go('network')} />;
    if (at === 'pin') return here && !pinSet && (
      <div className="wl-page-first__pins">
        {['New PIN', 'Repeat the PIN'].map((label, i) => (
          <PinField key={label} ref={pins[i]} label={label} help={i ? undefined : '4 to 8 digits'} digits={DIGITS} press="set.pin.set" keep start keys={keys} busy={works} onType={() => setBadPin(null)}
            error={badPin?.field === i ? badPin.text : !i && !badPin && said?.key === PIN ? said.text : undefined} onDone={() => { if (i) void forward(); else pins[1].current!.focus(); }} />
        ))}
      </div>
    );
    if (!field) return null;
    const text = textOf(now, field), stored = savedIn(now, field), proof = field === 'planner' && text.trim() === stored ? proofOf(now) : null;
    const note = proof?.ok ? proof.text : field !== 'name' && stored && text.trim() && text.trim() !== stored ? savedNow(stored) : undefined, book = bookSays();
    return (
      <>
        <RowName value={{ label: id, notes: `${id}says` }}>
          <TextField key={`${field} ${stored}`} large kind={field === 'network' ? 'number' : 'text'} value={text} hint={asked!.hint} most={field === 'name' ? 20 : undefined} press={field === 'network' ? 'first.save.network' : `first.save.${field}`} busy={busy.has(SAVE)} kept
            error={wrong ?? (said?.key === SAVE ? said.text : proof && !proof.ok ? proof.text : undefined)} note={note}
            onType={(value) => { setWrong(null); setTyped((all) => ({ ...all, [field]: { now: value, over: stored } })); }} onSave={() => void forward()} />
        </RowName>
        {at === 'airline' && (
          <ul><Row label={book.label} note={book.note} says={said?.key === BOOK ? said.text : undefined}>
            <Switch on={booksIn(now)} press="first.save.book" busy={busy.has(BOOK)} disabled={lost} onPress={(on) => void held.save(BOOK, ({ view: { version } }) => send('first.save.book', { version, on }))} />
          </Row></ul>
        )}
      </>
    );
  };
  const nextPress = at === 'apps' ? (view?.toolsChosen ? 'first.next' : 'first.save.tools') : at === 'ways' ? 'first.save.scenarios' : at === 'pin' ? 'first.done' : field && view && unsaved(view, field) !== null ? `first.save.${field}` : 'first.next';
  const skipPress = at === 'name' ? 'first.skip' : at === 'pin' ? 'first.done' : field ? `acct.skip.${field}` : null;
  return (
    <div className="wl-root">
      <AppShell title="First start" place={place} nav={nav} header={<Head told={told} lost={lost} />}>
        <div className="wl-page-first">
          {problem.setup && <div className="wl-page-first__problem"><Sentence tone="failed" icon="failed" second={problem.setup}>Your setup was not read.</Sentence>{again('setup', 'set.read')}</div>}
          {!view && !problem.setup && <Sentence tone={lost ? 'plain' : 'working'} work={!lost}>{lost ? 'Your setup is read when wayPoint is back.' : 'Reading your setup'}</Sentence>}
          {view && asked && (
            <>
              {lost && <Sentence tone="caution" icon="caution" second="What you typed stays here until it is back.">{UNANSWERED}</Sentence>}
              <Stops stops={stopsOf(view, at, pinSet)} still={works} onBack={go} />
              <div className="wl-page-first__question">
                <div>
                  <h2 className="wl-page-first__title" id={id} ref={title} tabIndex={-1} style={{ ...atEdge(asked.title), marginRight: atEdge(asked.title).left }}>{asked.title}</h2>
                  {asked.says && <p className="wl-page-first__says" id={`${id}says`}>{asked.says}</p>}
                </div>
                {at === 'apps' && problem.plugins && !catalogue && <div className="wl-page-first__problem"><Sentence tone="failed" icon="failed" second={problem.plugins}>The apps were not read.</Sentence>{again('plugins', 'plg.read')}</div>}
                {fields(view)}
                {refused && <Sentence tone="failed" icon="failed">{refused}</Sentence>}
                <div className="wl-page-first__go">
                  <div className="wl-page-first__next"><Button press={nextPress} busy={works} disabled={lost} wide onPress={() => void forward()}>{lastSays(at)}</Button></div>
                  {skipPress && !(at === 'pin' && (pinSet || !here)) && <Button kind="link" start press={skipPress} disabled={lost || works} onPress={() => void skip()}>Skip</Button>}
                  <div className="wl-page-first__later"><Button kind="link" press="first.done" disabled={lost || works} onPress={() => void later()}>Finish later</Button></div>
                </div>
                <Rows rows={whereOf(at, apps.where)} held={held} onPress={apps.press} />
                {under.length > 0 && <div>{texts(under)}</div>}
              </div>
            </>
          )}
        </div>
      </AppShell>
      {apps.over}
      {held.answer && <HistoryQuestion press={skips ? 'hist.question.skip' : 'hist.question.change'} answer={held.answer} />}
    </div>
  );
}
