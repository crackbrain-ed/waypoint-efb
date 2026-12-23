import { Fragment, useContext, useEffect, useRef, useState, type ReactElement } from 'react';
import type { SetupPost } from '../answer.ts';
import { askQueue } from '../asks.ts';
import { readingWords } from '../reading.ts';
import type { AppRow, FlowLine, SessionState, Snapshot } from '../state.ts';
import type { StartDraft } from '../startFields.ts';
import { usePageBanners } from '../useClosing.ts';
import { PopupsContext, usePopups } from '../usePopups.ts';
import { isAirline, leftOpenReason, scenarioName, shortDate, type BannerText, type ScenarioId } from '../viewModel.ts';
import { NextBar } from './ActionBar.tsx';
import { AddApp, type AppCalls } from './AddApp.tsx';
import { AppControls, appStates, BookingControls, ConnectControls, ForgetApp, ticksOf, ToolControls, WinctrlNote } from './AppControls.tsx';
import { Banner } from './Banner.tsx';
import { useSetup, type SetupCalls } from './FirstRun.tsx';
import { StartHeader } from './Header.tsx';
import { FindHelp } from './FindHelp.tsx';
import { Icon } from './Icon.tsx';
import { PcRow } from './PcOnly.tsx';
import { NavRail, PlacesContext, type OpenOnArrival } from './NavRail.tsx';
import { ScenarioSwitches } from './ScenarioSwitches.tsx';
import { Reading, Status } from './Reading.tsx';
import { NoTools, SwitchRow } from './Rows.tsx';
import { SwapSheet } from './SwapSheet.tsx';
import { ToolTile } from './ToolTile.tsx';
import { Tip } from './Tip.tsx';
import { tips } from '../tips.ts';
import { roleOf, SIM, toolOf, withRole, type Role } from '../tools.ts';

/** The line of what the tracker's app is let to send. */
const REPORT = 'report';

/** The take-over lines, whose switch hands a job to wayPoint. */
const lineTips: Partial<Record<Role, { about: (name: string) => string; words: string }>> = {
  network: { about: (name) => `filing on ${name}`, words: tips.network }, client: { about: (name) => `connecting ${name}`, words: tips.client },
  tracker: { about: (name) => name, words: tips.tracker }, planner: { about: (name) => `making the plan in ${name}`, words: tips.planner },
};
function lineTip(id: string) {
  const which = lineTips[roleOf(id)!];
  return which && <Tip id={`tip-flow-${id}`} about={which.about(toolOf(id).name)}>{which.words}</Tip>;
}

const sessionWords: Record<SessionState, string> = { checking: readingWords('session'), signedIn: 'Signed in', signedOut: 'Not signed in', cantTell: 'Sign-in not checked' };

/** What a line's state says; an account's is the live session's where wayPoint looks. */
function stateWords(line: FlowLine, session?: SessionState, last4?: string | null): string {
  if (roleOf(line.id) === 'realFlights') return line.state === 'account' ? `Key …${last4 ?? ''}` : 'Not added · adsb.lol used';
  if (line.state === 'found') return 'Found';
  if (line.state === 'missing') return 'Not found';
  if (line.state === 'notSetUp') return 'Not added';
  return session ? sessionWords[session] : 'ID saved';
}

/** The state, with words only where the pilot must know or act. The usual "Found" is not repeated down the list: a screen
    reader still hears it from a plain hidden span. */
function LineState({ line, session, last4 }: { line: FlowLine; session?: SessionState; last4?: string | null }) {
  const words = stateWords(line, session, last4);
  if (line.state === 'found' && roleOf(line.id) !== 'realFlights') {
    return <span className="wp-flow-step__state wp-visually-hidden">{words}</span>;
  }
  return (
    <Status reads={words === sessionWords.checking} as="span" className="wp-flow-step__state"
      icon={line.state === 'missing' ? 'mismatch' : line.state === 'notSetUp' ? 'needs-you' : null}>{words}</Status>
  );
}

/** The press behind a line's switch; null while the core has not said what its plugin is. */
function switchPost(line: FlowLine): SetupPost | null {
  const on = !line.control!.on;
  const role = roleOf(line.id);
  if (role === 'tracker') return ['pegasus', { on }];
  if (line.id === REPORT) return ['pegasus/submit', { on }];
  if (role === 'weather' || role === 'client' || line.id === SIM) return ['starting/tool', { id: line.id, start: on }];
  // An app of the pilot's has a group, and wayPoint's own lines have none.
  return line.group || role ? ['apps/app', { id: line.id, on }] : null;
}

/** Whether a line's switch says what wayPoint starts: in the tablet that is changed on the PC. */
const startsApp = (line: FlowLine) => /^(starting|apps)\//.test(switchPost(line)?.[0] ?? '');

export function FlowsPage({ snapshot, lost, draft, change, checkSessions, appChoices, browseApp, opening, onOpened, ...calls }: SetupCalls & AppCalls & {
  snapshot: Snapshot; lost: boolean; draft: StartDraft; change: (next: (now: StartDraft) => StartDraft) => void;
  /** The line to take the focus to once the page has read its view: a press elsewhere, or Back, that leads to it. */
  opening?: OpenOnArrival | null; onOpened?: () => void;
  checkSessions: () => Promise<void>;
}) {
  const go = useContext(PlacesContext);
  const { view, problem, busy, post, postTelling, looking, scan, readApps } = useSetup(calls);
  const [adding, setAdding] = useState(false);
  const app = useRef<HTMLDivElement>(null);
  const { popups, sheet, openSheet, closeSheet, returnFocus } = usePopups(app, adding, false, { pinned: false, hide: () => {} });
  const addFrom = useRef<HTMLElement | null>(null);
  // The one line that is open on its app's own controls. Only the page knows it: opening and shutting post nothing.
  const [opened, setOpened] = useState<string | null>(null);
  const scenario: ScenarioId = draft.picked ?? draft.scenario ?? snapshot.setup.featured as ScenarioId | null ?? 'justFly';
  const lines = view?.flows?.[scenario] ?? [];
  // A line that left is shut: its app added again does not open by itself.
  if (view && opened && !lines.some((l) => l.id === opened)) setOpened(null);

  // The start order: the lines with a side of MSFS. It is changed on the PC only.
  const placed = lines.flatMap((l, i) => (l.place ? [i] : []));
  const canOrder = !!view?.apps?.canChange && placed.length > 1;
  const capOf = (i: number) => {
    const { place } = lines[i];
    if (i !== lines.findIndex((l) => l.place === place)) return null;
    return place === 'before' ? 'Before MSFS' : place === 'after' ? 'After MSFS is ready' : null;
  };
  /** Where a press takes a line: one place along, across MSFS, or nowhere. */
  const stepTo = (i: number, up: boolean): 'along' | 'across' | null => {
    const next = placed[placed.indexOf(i) + (up ? -1 : 1)];
    return next === undefined ? null : lines[next].place === 'sim' ? 'across' : 'along';
  };
  const moveId = (id: string, up: boolean) => `move-${id}-${up ? 'up' : 'down'}`;
  // The focus stays with the line that moved, changed its time or left: the first of these that is there and can be pressed.
  const backTo = useRef<string[] | null>(null);
  useEffect(() => {
    if (!backTo.current || busy) return;
    const ids = backTo.current;
    backTo.current = null;
    ids.map((id) => document.getElementById(id)).find((el) => el && !(el as HTMLButtonElement).disabled)?.focus();
  }, [view, busy]);
  const move = (id: string, up: boolean) => {
    backTo.current = [moveId(id, up), moveId(id, !up)];
    return post('flows/move', { scenario, id, up });
  };
  // The app being forgotten: what was typed in its options and not saved yet is not sent after it.
  const forgetting = useRef<string | null>(null);
  /** A press on an open line's own controls. */
  const changeApp = (...what: SetupPost) => {
    if (what[0] === 'apps/app' && what[1].id === forgetting.current) return;
    if (what[0] === 'apps/app' && what[1].forget) {
      const { id } = what[1];
      forgetting.current = id;
      backTo.current = [`change-${id}`, 'flow-title'];
      // That save waits for a timer of its own (StartOptions): it comes before this one.
      void post(...what).finally(() => { setTimeout(() => { forgetting.current = null; }); });
      return;
    }
    if (what[0] === 'apps/app' && what[1].on === false) backTo.current = [`change-${what[1].id}`, 'flow-title'];
    else if (what[0] === 'apps/app' && what[1].moment) backTo.current = [`moment-${what[1].id}`];
    void post(...what);
  };
  /** A service's account is in Settings, Plugins: there at once, its row open. */
  const openAccount = (which: string) => {
    // A look, in the background, whether the pilot is still signed in there.
    checkSessions().catch(() => {});
    go('settings', { plugin: which });
  };
  // Back from there, or sent here from there: the focus goes to the line's own press, or to the flow where it has no such line.
  useEffect(() => {
    if (!opening?.line || !view) return;
    onOpened?.();
    const presses = [`change-${opening.line}`, `account-${opening.line}`];
    [...(opening.back ? presses.reverse() : presses), 'flow-title'].map((id) => document.getElementById(id)).find((el) => el)?.focus();
  });
  const openAdd = (from: HTMLElement) => {
    addFrom.current = from;
    setAdding(true);
  };
  const closeAdd = () => {
    returnFocus(addFrom.current);
    setAdding(false);
  };
  const appRows = new Map(view?.apps?.groups.flatMap((g) => g.apps.map((a) => [a.id, a] as const)));
  // Why an app stayed open, on its own line; not from a page that no longer hears the core.
  const left = new Map(lost ? [] : snapshot.closing?.tools.filter((t) => t.state !== 'closing').map((t) => [t.id, leftOpenReason(t.why)] as const));
  /** What a line opens on; null for one with nothing of its own. An app of the pilot's is changed on the PC only. */
  const detailsOf = (line: FlowLine): { app?: AppRow; state?: string; edits: boolean } | null => {
    if (!view) return null;
    // What booking means for the account stands beside its switch, so it is in the opened line.
    if (roleOf(line.id) === 'airline') return !line.pluginOut && view.airline === 'saved' ? { edits: true } : null;
    const row = appRows.get(line.id);
    const state = row && row.state !== 'missing' ? appStates[row.state] : undefined;
    if (row && !row.tool) return { app: row, state, edits: !!view.apps?.canChange };
    const { starts, closes } = ticksOf(view, line.id);
    // Connecting is switched in the client's line, also when it isn't found, so that it can be turned off; in the tablet too.
    // Not while its plugin is out: then only the ticks for the program itself are left.
    const connects = roleOf(line.id) === 'client' && !line.pluginOut;
    return starts || closes || connects ? { state, edits: !__TABLET__ || connects } : null;
  };
  /** What wayPoint does for the pilot at a service, where the line's own switch says it: only once the account is there. */
  const forMe = (line: FlowLine): { on: boolean; enabled: boolean; post: (on: boolean) => SetupPost } | null => {
    // Its plugin is not in use: there is nothing to switch.
    if (!line.control) return null;
    const role = roleOf(line.id);
    if (role === 'network' && view?.vatsim === 'saved') return { on: view.fileForMe === true, enabled: true, post: (on) => ['vatsim/window', { on }] };
    // On an airline's flight its site makes the plan; in the pilot's own browser they press Generate themselves.
    if (role === 'planner' && view?.simbrief === 'saved' && !isAirline(scenario)) {
      return { on: view.makePlan === true && !view.simBriefInBrowser, enabled: !view.simBriefInBrowser, post: (on) => ['simbrief/make', { on }] };
    }
    return null;
  };
  /** A line's text presses, in the order they always stood: Locate, Swap, Account. */
  const pressesOf = (line: FlowLine) => [
    // A program that is not found is found again from Add an app: Scan again, or pick it by hand. That is no help for one whose plugin is out.
    !__TABLET__ && line.state === 'missing' && !line.pluginOut && line.control?.kind !== 'account' && (
      <button type="button" key="locate" className="wp-button wp-button--ghost wp-button--sm" aria-label={`Locate ${line.name}`}
        disabled={!view} onClick={(e) => openAdd(e.currentTarget)}>Locate</button>
    ),
    !__TABLET__ && line.control?.kind === 'swap' && line.state !== 'missing' && (
      <button type="button" key="swap" className="wp-button wp-button--ghost wp-button--sm" aria-label={`Swap ${line.name}`}
        onClick={(e) => openSheet('swap', e.currentTarget)}>Swap</button>
    ),
    line.control?.kind === 'account' && (
      <button type="button" key="account" id={`account-${line.id}`} className="wp-button wp-button--ghost wp-button--sm" aria-label={`${line.name} account, in Settings`}
        onClick={() => openAccount(line.id)}>Account</button>
    ),
  ].filter((press): press is ReactElement => !!press);
  const flight = snapshot.flight;
  const open = !!flight && (flight.status === 'open' || flight.status === 'interrupted') && (!!flight.start || flight.active);
  const ask = open ? askQueue(snapshot, null, null)?.current : null;

  const told: BannerText[] = problem ? [{ tone: 'needs-you', icon: 'needs-you', title: problem, body: '' }] : [];
  const banners = usePageBanners(told, snapshot, lost);
  const addButton = __TABLET__ ? null : (
    <button type="button" className="wp-button wp-button--lg" disabled={!view} onClick={(e) => openAdd(e.currentTarget)}>
      <Icon name="plus" />Add an app
    </button>
  );
  return (
    <PopupsContext.Provider value={popups}>
      <div className="wp-app" ref={app}>
        <NavRail snapshot={snapshot} page="flows" />
        <StartHeader now={snapshot.now} place="flows" update={snapshot.flight ? undefined : snapshot.update} />
        {open ? (
          <NextBar icon="plane" title={ask?.title ?? 'A flight is open'} line="It is shown on Fly.">
            <button type="button" className="wp-button wp-button--primary wp-button--lg" onClick={() => go(null)}>Open Fly</button>
            {addButton}
          </NextBar>
        ) : (
          <NextBar icon="flows" title={scenarioName(scenario)} line="What happens, in which order, and which apps do it">{addButton}</NextBar>
        )}
        <Banner banners={banners} />
        <main className="wp-app__main">
          <div className="wp-app__content wp-page wp-flows">
            <h1 className="wp-visually-hidden" tabIndex={-1}>Flows</h1>
            <ScenarioSwitches scenario={scenario} online={draft.online} pick={(picked, online) => change((now) => ({ ...now, picked, online }))} />
            <section className="wp-card" aria-labelledby="flow-title">
              <div className="wp-card__header">
                <h2 className="wp-card__title" id="flow-title" tabIndex={-1}>{scenarioName(scenario)}</h2>
                <Tip id="tip-flow-actions" about="Account and Swap" align="end">{tips.actions}</Tip>
                {snapshot.setup.featured === scenario && snapshot.setup.featuredAt && (
                  <span className="wp-card__meta"><Icon name="calendar" />Last flown {shortDate(snapshot.setup.featuredAt)}</span>
                )}
              </div>
              <ol className="wp-flow-steps wp-flow-steps--lines">
                {lines.map((line, i) => {
                  // One control place: the switch, or else the one press. The state, and a press beside a switch, stand beside the name.
                  const presses = pressesOf(line);
                  const details = detailsOf(line);
                  const mine = forMe(line);
                  const control = mine ? (
                    <button type="button" className="wp-switch" role="switch" aria-checked={mine.on} aria-label={line.name}
                      disabled={busy || !mine.enabled} onClick={() => void post(...mine.post(!mine.on))}><span className="wp-switch__thumb" /></button>
                  ) : __TABLET__ && line.control?.kind === 'switch' && startsApp(line) ? (
                    <span className="wp-flow-step__state">{line.control.on ? 'On' : 'Off'}</span>
                  ) : line.control?.kind === 'switch' ? (
                    <button type="button" className="wp-switch" role="switch" aria-checked={line.control.on} aria-label={line.name}
                      disabled={busy || !line.control.enabled || details?.edits === false || !switchPost(line)} onClick={() => void post(...switchPost(line)!)}><span className="wp-switch__thumb" /></button>
                  ) : presses.shift();
                  const isOpen = !!details && opened === line.id;
                  const word = details?.edits ? 'Change' : 'Details';
                  const about = [details?.state, !details?.edits && (__TABLET__ ? 'On the PC.' : 'Changes are made on the PC')].filter(Boolean).join(' · ');
                  const takesOff = !!details?.app && details.edits && line.group === 'own';
                  return (
                  <Fragment key={line.id}>
                  {capOf(i) && <li className="wp-flow-cap"><h3>{capOf(i)}</h3></li>}
                  <li className="wp-flow-step" data-open={isOpen ? '' : undefined} data-state={line.state === 'missing' ? 'missing' : line.state === 'notSetUp' ? 'needs-you' : line.byWayPoint ? 'verified' : undefined}>
                    <span className="wp-flow-step__order">{i + 1}</span>
                    {line.group ? <ToolTile id={line.id} group={line.group} tint="slate" size="sm" /> : <ToolTile id={line.id === REPORT ? withRole('tracker') : line.id} size="sm" />}
                    <span className="wp-flow-step__text">
                      <span className="wp-flow-step__head">
                        <span className="wp-flow-step__name">{line.name}</span>
                        <LineState line={line} last4={view?.realWorld?.last4} session={roleOf(line.id) === 'network' && !snapshot.setup.fileForMe ? undefined : snapshot.sessions?.[line.id]} />
                        {presses}
                        {details && (
                          <button type="button" className="wp-button wp-button--ghost wp-button--sm wp-flow-step__toggle" id={`change-${line.id}`}
                            aria-label={`${word} ${line.name}`} aria-expanded={isOpen} aria-controls={isOpen ? `line-${line.id}` : undefined}
                            onClick={() => { popups.close(); setOpened(isOpen ? null : line.id); }}>{word}<Icon name="chevron-down" /></button>
                        )}
                      </span>
                      <span className="wp-flow-step__note">{line.does}{(roleOf(line.id) !== 'planner' || mine) && lineTip(line.id)}</span>
                      {line.trouble && <span className="wp-flow-step__left">{line.trouble}</span>}
                      {left.has(line.id) && <span className="wp-flow-step__left">Still open: {left.get(line.id)}</span>}
                      {roleOf(line.id) === 'tracker' && line.state === 'missing' && <FindHelp id={line.id} />}
                    </span>
                    <span className="wp-flow-step__control">{control}</span>
                    {/* The arrows stand in one place on every line; a line that is not moved keeps the room. */}
                    {canOrder && (line.place === 'before' || line.place === 'after' ? (
                      <span className="wp-flow-step__move">
                        {([true, false] as const).map((up) => {
                          const to = stepTo(i, up);
                          return (
                            <button type="button" key={String(up)} id={moveId(line.id, up)} disabled={busy || !to}
                              aria-label={`Move ${line.name} ${to === 'across' ? (up ? 'before MSFS' : 'after MSFS') : up ? 'up' : 'down'}`}
                              onClick={() => void move(line.id, up)}><Icon name={up ? 'chevron-up' : 'chevron-down'} /></button>
                          );
                        })}
                      </span>
                    ) : <span className="wp-flow-step__move" aria-hidden="true" />)}
                    {isOpen && (
                      <div className="wp-flow-step__panel" id={`line-${line.id}`} role="group" aria-label={line.name}>
                        {roleOf(line.id) === 'airline' ? <BookingControls view={view!} busy={busy} post={changeApp} />
                          : __TABLET__ ? null : !details.app ? <ToolControls id={line.id} name={line.name} view={view!} busy={busy} post={changeApp} />
                          : details.edits && <AppControls app={details.app} busy={busy} post={changeApp} start />}
                        {roleOf(line.id) === 'client' && !line.pluginOut && <ConnectControls view={view!} busy={busy} post={changeApp} />}
                        {about && <div className="wp-flow-step__about"><p>{about}</p></div>}
                        {/* One switch serves every flow, and nothing is forgotten by it: the words say both. */}
                        {takesOff && (
                          <div className="wp-flow-step__about">
                            <p id={`off-${line.id}`}>wayPoint keeps its options and the file you approved, and the app stays under Add an app.</p>
                            <button type="button" className="wp-button wp-button--ghost wp-button--sm" aria-label={`Take off every flow: ${line.name}`} aria-describedby={`off-${line.id}`}
                              disabled={busy} onClick={() => changeApp('apps/app', { id: line.id, on: false })}>Take off every flow</button>
                          </div>
                        )}
                        {takesOff && <ForgetApp app={details.app!} busy={busy} post={changeApp} />}
                      </div>
                    )}
                  </li>
                  </Fragment>
                  );
                })}
              </ol>
              {canOrder && (
                <div className="wp-flow-foot">
                  <p>{view!.suggestedOrder ? 'This is the order wayPoint suggests. It is the same in every flow.' : 'This is your own order. It is the same in every flow.'}</p>
                  {!view!.suggestedOrder && (
                    <button type="button" className="wp-button wp-button--sm" disabled={busy} onClick={() => void post('flows/suggested')}>Use the suggested order</button>
                  )}
                </div>
              )}
              {!__TABLET__ && view && !canOrder && placed.length > 1 && <div className="wp-flow-foot"><p>The start order can be changed only on the PC.</p></div>}
              {!view && !problem && <Reading id="setup" />}
              {__TABLET__ ? <PcRow icon="app" title="Which apps wayPoint starts and closes, and in which order" /> : view && (
                <div className="wp-flow-mains" role="group" aria-label="Starting and closing your apps">
                  <WinctrlNote view={view} />
                  <SwitchRow icon="play" title="Start my apps and MSFS" on={view.starting.on} busy={busy} toggle={(on) => void post('starting', { on })} />
                  {view.starting.on && view.starting.tools.length === 0 && <NoTools />}
                  <SwitchRow icon="plug" title="Close my apps when MSFS closes" on={view.closing.on} busy={busy} toggle={(on) => void post('closing', { on })} />
                  {view.closing.on && view.closing.tools.length === 0 && <NoTools />}
                </div>
              )}
            </section>
          </div>
        </main>
        {view && sheet === 'swap' && (
          <SwapSheet view={view} busy={busy} onClose={closeSheet} swap={(to) => void post('flows/swap', { to })} />
        )}
        {adding && (
          <AddApp appChoices={appChoices} browseApp={browseApp} onClose={closeAdd}
            found={{ apps: view?.apps, looking, problem, scan: () => void scan(), readApps, busy, forget: (id, refused) => {
              backTo.current = [`forget-press-${id}`, 'dialog-title'];
              void postTelling(refused, 'apps/app', { id, forget: true });
            } }}
            onPick={(picked) => { closeAdd(); void post('apps/app', { id: picked.id, on: true }); }} />
        )}
      </div>
    </PopupsContext.Provider>
  );
}
