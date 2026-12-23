import { useContext, type ReactNode } from 'react';
import { callsignOf, headerMeta, routeOf } from '../flightPage.ts';
import { passShown } from '../flyModel.ts';
import type { Snapshot, ToolState as Tool } from '../state.ts';
import { askQueue } from '../asks.ts';
import { toolOf, toolOfAsk, withRole } from '../tools.ts';
import { twinLine } from '../twin.ts';
import { formatTime, hasPlan, headerDate, isOnline, localTime, networkOf, staleWords, waitingForFlight, simComing, simNotLinkedYet } from '../viewModel.ts';
import { ChartsButton } from './ChartsButton.tsx';
import { NetworkMenu, type NetworkActions } from './HeaderMenus.tsx';
import { Icon } from './Icon.tsx';
import { ToolTile } from './ToolTile.tsx';
import { PlacesContext } from './NavRail.tsx';
import { LockButton } from './LockButton.tsx';
import { places, type PlaceId } from '../tips.ts';
import type { UpdateView } from '../state.ts';
import { updateLine } from '../update.ts';

const networkStates = {
  online: { status: 'online', icon: 'globe', words: (net: string) => `On ${net}` },
  notConnected: { status: 'not-connected', icon: 'plug', words: (net: string) => `Not on ${net}` },
  offline: { status: 'offline', icon: 'globe', words: () => 'Offline flight' },
  unknown: { status: 'unknown', icon: 'unknown', words: (net: string) => `${net} · not read` },
  away: { status: 'away', icon: 'coffee', words: () => 'Away' },
  other: { status: 'not-connected', icon: 'plug', words: () => 'Another callsign' },
};

/** The network as a state, never a bare network name. */
export function NetworkBadge({ network, scenario, since }: { network: keyof typeof networkStates; scenario: string | null | undefined; since?: string }) {
  const { status, icon, words } = networkStates[network];
  return <span className="wp-badge wp-flight-header__network" data-status={status}><Icon name={icon} />{words(networkOf(scenario))}{since && `, offline since ${formatTime(since)}`}</span>;
}

/**
 * The four places: the place's name and its one line (README rule 16), then both clocks with today's date under them.
 * Local is the zone of the browser showing the page.
 */
export function StartHeader({ now, place, line: own, update, timeZone = Intl.DateTimeFormat().resolvedOptions().timeZone }: {
  now: string; place: PlaceId; timeZone?: string;
  /** The place's line as it is now; its usual one when left out. */
  line?: string;
  /** A newer version adds a quiet line to the place line. Left out during a flight. */
  update?: UpdateView;
}) {
  const { name, line } = places[place];
  const ready = updateLine(update);
  // "Mon 14 Dec": the short form of the header's date.
  const date = headerDate(now, timeZone).replace(/^(\w{3})\w*/, '$1');
  return (
    <header className="wp-app__header wp-flight-header">
      <p className="wp-place"><span className="wp-place__name">{name}</span><span className="wp-place__line">{own ?? line}{ready && <> · <span className="wp-place__update">{ready}</span></>}</span></p>
      <div className="wp-flight-header__end">
        <LockButton />
        <div className="wp-clock">
          <time className="wp-clock__utc" dateTime={now}>{formatTime(now)}</time>
          <span className="wp-clock__local">{localTime(now, timeZone)} · <span className="wp-clock__date">{date}</span></span>
        </div>
      </div>
    </header>
  );
}

type NetworkId = keyof typeof networkStates;
/** Which network mark a flight wears, and since when it is away. */
function markOf(s: Snapshot): { id: NetworkId; since?: string } {
  const { away, network, start } = s.flight ?? {};
  if (away?.offline) return away.unasked ? { id: away.observer ? 'other' : 'notConnected' } : { id: 'away', since: away.since };
  return { id: network?.state ?? (isOnline(start?.scenario) ? 'unknown' : 'offline') };
}

export function Header({ snapshot, toolsOpen, onTools, ticket, more, network }: {
  snapshot: Snapshot | null; toolsOpen: boolean; onTools: (from: HTMLElement) => void;
  /** While Dispatch runs the ticket is the page: it says what is going on, and what asks. */
  ticket?: boolean;
  more?: ReactNode;
  /** What can be done about the network, and the word of what wayPoint does there; left out where it is only told. */
  network?: NetworkActions & { word: string | null };
}) {
  const go = useContext(PlacesContext);
  if (!snapshot) return <header className="wp-app__header wp-flight-header" />;
  const { flight } = snapshot;
  const { id, since } = markOf(snapshot);
  const { status, icon } = networkStates[id];
  const net = networkOf(flight?.start?.scenario);
  const words = networkStates[id].words(net);
  const early = !snapshot.stage.id || ['prepare', 'taxiOut', 'climb'].includes(snapshot.stage.id);
  const mark = network && <NetworkMenu name={net} status={status} icon={icon} words={since ? <span>{words}<span className="ol-net__since">, offline since {formatTime(since)}</span></span> : words} away={!!flight?.away} early={early} {...network} />;
  const end = <HeaderEnd snapshot={snapshot} toolsOpen={toolsOpen} onTools={onTools} quiet={ticket} more={more} />;
  if (ticket) {
    return (
      <header className="wp-app__header wp-flight-header">
        <p className="wp-place"><span className="wp-place__name">Fly</span></p>
        {/* The ticket says who is online; a time away has no other place than the mark. */}
        {flight?.status === 'open' && flight.away && mark}
        {end}
      </header>
    );
  }
  const twin = twinLine(flight?.twin);
  const [callsign, route, meta] = [callsignOf(snapshot), routeOf(snapshot), headerMeta(snapshot)];
  const menu = flight?.status === 'open' && (flight.network || flight.away);
  return (
    <header className="wp-app__header wp-flight-header">
      <div className="wp-flight-header__stack">
        <div className="wp-flight-header__id">
          {callsign && <span className="wp-flight-header__callsign">{callsign}</span>}
          {(route || meta) && <span className="wp-flight-header__meta">{route && <b>{route}</b>}{route && meta && ' · '}{meta}</span>}
          {menu && mark ? mark : <NetworkBadge network={id} scenario={flight?.start?.scenario} since={since} />}
          {/* While the pass is on the page, the button stands there. */}
          {!passShown(snapshot) && <ChartsButton snapshot={snapshot} small />}
        </div>
        {twin && (
          <p className="wp-flight-header__twin">
            {/* The press opens Flightradar24's row in Settings, Plugins, at the field for a new key. It stands beside the words, never cut
                off with them; an in-page link: a reload would drop the token. */}
            {twin.repair === 'flows' ? <>
              <span className="wp-flight-header__words">{twin.words}</span>
              {__TABLET__ ? <span className="wp-flight-header__fix">Enter a new key on the PC.</span>
                : <a className="wp-link wp-flight-header__fix" href="#" onClick={(e) => { e.preventDefault(); go('settings', { plugin: withRole('realFlights'), refused: true }); }}>Enter a new key</a>}
            </> : twin.words}
            {twin.attribution && <small className="wp-flight-header__source">{twin.attribution}</small>}
          </p>
        )}
      </div>
      {end}
    </header>
  );
}

/** The end of a flight's header: the apps, the lock and the clock. */
function HeaderEnd({ snapshot, toolsOpen, onTools, quiet, more }: { quiet?: boolean; more?: ReactNode; snapshot: Snapshot; toolsOpen: boolean; onTools: (from: HTMLElement) => void }) {
  return (
    <div className="wp-flight-header__end">
      {more}
      <button type="button" className="wp-tool-strip" aria-haspopup="dialog" aria-expanded={toolsOpen} onClick={(e) => onTools(e.currentTarget)}>
        <span className="wp-visually-hidden">Apps: </span>
        <ToolState snapshot={snapshot} quiet={quiet} />
      </button>
      <LockButton />
      <div className="wp-clock">
        <time className="wp-clock__utc" dateTime={snapshot.now}>{formatTime(snapshot.now)}</time>
      </div>
    </div>
  );
}

/** Quiet while all is well; a sim that needs attention steps forward with its name and one line. */
function ToolState({ snapshot, quiet }: { snapshot: Snapshot; quiet?: boolean }) {
  const { sim, flight, recorder, now } = snapshot;
  const name = sim.name ?? 'MSFS';
  const word = <span className="wp-tool-strip__word">Apps</span>;
  const forward = (status: string, icon: string, state: string) => (
    <>
      <span className="wp-tool-strip__forward" data-status={status}>
        <ToolTile id="msfs2024" icon="sim" tint="slate" size="sm">
          <span className="wp-tile-badge" data-status={status}><Icon name={icon} /></span>
        </ToolTile>
        <span className="wp-tool-strip__text">
          <span className="wp-tool-strip__name">{name}</span>
          <span className="wp-tool-strip__state"><Icon name={icon} />{state}</span>
        </span>
      </span>
      {word}
    </>
  );
  const interruption = flight?.interruption;
  if (interruption?.resumeWaiting) {
    return (
      <>
        <span className="wp-tool-strip__tiles">
          <span className="wp-icon-tile wp-icon-tile--xs" data-tint="azure">
            <Icon name="plane" /><span className="wp-tile-badge" data-status="needs-you"><Icon name="hand" /></span>
          </span>
          <span className="wp-visually-hidden">Your aircraft is needed. </span>
        </span>
        <span className="wp-tool-strip__dot" data-state={sim.state === 'off' ? 'partial' : undefined} />
        {word}
        <span className="wp-visually-hidden">: {sim.state !== 'off' ? 'all running' : `${name} isn't ${simNotLinkedYet(snapshot) ? 'connected yet' : 'running'}`}</span>
      </>
    );
  }
  if (sim.state === 'off' && !simNotLinkedYet(snapshot) && interruption?.cause === 'simClosed') return forward('idle', 'stopped', `Stopped ${formatTime(interruption.at)}`);
  const quietFor = (Date.parse(now) - Date.parse(sim.since)) / 1000;
  // A flight with a flow of tools: the asking one steps out, and the dot speaks for all of them.
  const asking = quiet ? null : askQueue(snapshot, null).current?.ask;
  if (flight && hasPlan(flight.start?.scenario) && sim.state !== 'noData' && sim.state !== 'paused' && recorder.state !== 'failed') {
    const states = flowStates(snapshot);
    const tool = asking && toolOf(toolOfAsk(asking.id, flight.start?.scenario));
    const missing = states.filter((t) => !isUp(t.state)).map((t) => `${toolOf(t.id).name}: ${toolWords[t.state]}`);
    const said = inLine(startHeadline(snapshot)) ?? (missing.length ? missing.join(', ') : null);
    return (
      <>
        {tool && (
          <span className="wp-tool-strip__tiles">
            <ToolTile id={tool.id} icon={tool.icon} size="xs">
              <span className="wp-tile-badge" data-status="needs-you"><Icon name="hand" /></span>
            </ToolTile>
            <span className="wp-visually-hidden">{tool.name} is asking. </span>
          </span>
        )}
        <span className="wp-tool-strip__dot" data-state={said ? 'partial' : undefined} />
        {word}
        <span className="wp-visually-hidden">: {said ?? 'all running'}</span>
      </>
    );
  }
  if (sim.state === 'noData' && !waitingForFlight(snapshot)) return forward('stale', 'stale', staleWords('No data', quietFor));
  if (sim.state === 'paused') return forward('paused', 'paused', staleWords('Paused', quietFor));
  const problem = recorder.state === 'failed' ? "the flight isn't being saved"
    : startHeadline(snapshot) ? inLine(startHeadline(snapshot))
    : sim.state === 'off' ? `MSFS isn't ${simNotLinkedYet(snapshot) ? 'connected yet' : 'running'}`
    : sim.mainMenu ? 'MSFS is at the main menu'
    : waitingForFlight(snapshot) ? 'waiting for a flight' : null;
  return (
    <>
      <span className="wp-tool-strip__dot" data-state={problem ? 'partial' : undefined} />
      {word}
      <span className="wp-visually-hidden">: {problem ?? 'all running'}</span>
    </>
  );
}

export const toolWords = {
  running: 'Running', notRunning: 'Not running', cantTell: 'Not known', planRead: 'Plan read', noPlan: 'No plan yet',
  starting: 'Starting...', waiting: 'Waiting', wasRunning: 'Was already running', didntStart: "Didn't start", withSim: 'With the sim',
  loading: 'Loading, not ready yet', notReady: 'Not ready',
};

/** The tools as the page shows them: MSFS's program running is not MSFS running while it still loads. */
export const toolRows = (s: Snapshot): (Omit<Tool, 'state'> & { state: keyof typeof toolWords })[] =>
  s.tools.map((t) => {
    const coming = t.id === 'msfs2024' && isUp(t.state) ? simComing(s) : null;
    return coming === 'loading' || coming === 'notReady' ? { ...t, state: coming } : t;
  });

export const isUp = (state: keyof typeof toolWords): boolean => state === 'running' || state === 'planRead' || state === 'wasRunning';

/** A headline after a colon: its first letter small, unless it starts a name in capitals. */
const inLine = (text: string | null) => text?.replace(/^[A-Z](?![A-Z])/, (c) => c.toLowerCase()) ?? null;

/** What the run of starting has to say at the head of the tools; null when it has nothing to. */
export function startHeadline(s: Snapshot): string | null {
  const run = s.flight?.starting;
  if (!run) return null;
  if (run.sim === 'waiting') return 'Waiting for MSFS';
  if (run.sim === 'notReady') return 'MSFS not ready';
  if (run.sim === 'closed') return 'MSFS closed';
  if (run.live && !run.held) return 'Starting';
  if (run.missing.length === 0) return null;
  return run.tools.every((t) => !run.missing.includes(t.id) || t.state === 'didntStart') ? `${run.missing.length} didn't start` : `${run.up} of ${run.of} running`;
}

/** The ticked tools of this flight's flow, in flow order. */
export function flowStates(s: Snapshot) {
  return (s.flight?.flow ?? []).flatMap((id) => toolRows(s).filter((t) => t.id === id));
}
