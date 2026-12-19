import type { Interruption, Snapshot } from '../state.ts';
import { altitudeText, ask, formatTime, stageName, type BannerText, simNotLinkedYet } from '../viewModel.ts';
import { Line } from './Banner.tsx';
import { Icon } from './Icon.tsx';
import { Dialog } from './Modal.tsx';
import { StatusRow } from './ToolsSheet.tsx';

const cannotTell = {
  simClosed: ['Where the aircraft is now', 'The sim keeps no flight in progress'],
  coreRestart: ['What happened while wayPoint was closed', 'Nothing was recorded then'],
  flightReplaced: ['Whether it is the same flight', "wayPoint doesn't match aircraft or positions"],
};
const gapNotes = {
  simClosed: 'The time without the sim is marked on the strip as not recorded.',
  coreRestart: 'The time wayPoint was closed is marked on the strip as not recorded.',
  flightReplaced: 'The time in between is marked on the strip as not recorded.',
};

/** What Resume does, as the core would do it now. */
function resumeNote(i: Interruption): string {
  const what = !i.resumeWaits ? 'Resume takes effect at once.'
    : i.cause === 'flightReplaced' ? 'Resume waits for your aircraft.' : 'Resume waits for the sim and the aircraft.';
  const since = i.resumeSplits ? ' The flights recorded after this one landed stay as new flights.'
    : i.recordingSince ? ` What has been recorded since ${formatTime(i.recordingSince)} becomes part of this flight.` : '';
  return `${what}${since} ${gapNotes[i.cause]}`;
}

export interface Answering { busy: boolean; error: string | null }
/** The countdown is drawn in the dialog too: the page's own line is behind it and inert. */
export interface Closing { countdown: BannerText | null; refused: string | null }

export const Failed = ({ error }: { error: string | null }) => error && (
  <div className="wp-banner" data-tone="needs-you" role="alert">
    <span className="wp-banner__icon"><Icon name="needs-you" /></span>
    <p className="wp-banner__text"><span className="wp-banner__body">{error}</span></p>
  </div>
);

const Group = ({ id, title, until, children }: { id: string; title: string; until?: string; children: React.ReactNode }) => (
  <section className="wp-source-group" aria-labelledby={id}>
    <div className="wp-source-group__head"><b id={id}>{title}</b>{until && <span>{until}</span>}</div>
    {children}
  </section>
);

/** 06 frame 2: what was recorded, what has been seen since and what can't be told. */
export function RecoveryDialog({ snapshot, answering, countdown, refused, onResume, onEnd }: {
  snapshot: Snapshot; answering: Answering; onResume: () => void; onEnd: () => void;
} & Closing) {
  const flight = snapshot.flight!;
  const i = flight.interruption!;
  const at = formatTime(i.at);
  const off = i.offBlocksAt;
  const first = i.firstStage;
  const seen = i.lastSeen && altitudeText(i.lastSeen.pressureAltitudeFt, i.lastSeen.altitudeFt);
  const running = snapshot.sim.state !== 'off';
  const loading = simNotLinkedYet(snapshot);
  const [label, reason] = cannotTell[i.cause];
  // A stage this page doesn't know is left out.
  const before = i.stageBefore && stageName(i.stageBefore);
  const flown = first && before ? [...new Set([stageName(first), before])].filter(Boolean).join(' to ') : "Can't tell";
  return (
    <Dialog wide title={ask(snapshot)!.title}>
      <div className="wp-dialog__body">
        {countdown && <Line banner={countdown} className="wp-banner" />}
        <p>wayPoint saved the flight up to that moment; a flight is saved every 5 s. Here is what it knows.</p>
        <div className="wp-dialog__cols">
          <Group id="recorded" title="Recorded" until={`until ${at}`}>
            <ul className="wp-status-list">
              <StatusRow status="idle" icon="map-pin" name="Track and times" stateIcon="record"
                state={off ? `Off blocks ${formatTime(off)} to ${at}` : `${formatTime(flight.startedAt)} to ${at}`} />
              <StatusRow status="idle" icon="stages" name="Stages" stateIcon="record"
                state={flown} />
              <StatusRow status="idle" icon="altitude" name="Last seen" stateIcon="record"
                state={seen ? `${seen.text}${seen.unit ? ` ${seen.unit}` : ''}` : "Can't tell"} />
            </ul>
          </Group>
          <Group id="since" title="Known since">
            <ul className="wp-status-list">
              <StatusRow tool="msfs2024" status={running ? 'ok' : 'idle'} tint="slate" icon="sim" name={snapshot.sim.name ?? 'MSFS'}
                stateIcon={running ? 'ok' : loading ? 'hourglass' : 'stopped'}
                state={running ? 'Running' : loading ? 'Not connected yet' : 'Not running'} />
              {i.recordingSince && (
                <StatusRow status="ok" icon="record" name="Recording again" stateIcon="ok" state={`Since ${formatTime(i.recordingSince)}`} />
              )}
            </ul>
          </Group>
          <Group id="cant" title="Can't tell">
            <div className="wp-sourced-value wp-sourced-value--stacked wp-sourced-value--text" data-state="unavailable">
              <span className="wp-sourced-value__label wp-icon-label"><Icon name="map-pin" />{label}</span>
              <span className="wp-sourced-value__value"><Icon name="unknown" />Can't tell</span>
              <span className="wp-sourced-value__meta"><span>{reason}</span></span>
            </div>
          </Group>
        </div>
        <Failed error={answering.error} />
        <Failed error={refused} />
      </div>
      <div className="wp-dialog__actions">
        <button type="button" className="wp-button" disabled={answering.busy} onClick={onEnd}>End as incomplete…</button>
        <button type="button" className="wp-button wp-button--primary" disabled={answering.busy} onClick={onResume}>
          <Icon name="play" />Resume flight
        </button>
      </div>
      <p className="wp-inline-note"><Icon name="info" />{resumeNote(i)}</p>
    </Dialog>
  );
}

/** 06 frame 5: everything that is kept, missing or dropped, before it is pressed. */
export function EndConfirm({ snapshot, answering, countdown, refused, onKeep, onEnd }: {
  snapshot: Snapshot; answering: Answering; onKeep: () => void; onEnd: () => void;
} & Closing) {
  const flight = snapshot.flight!;
  const i = flight.interruption!;
  const missing = i.landedAt ? 'the rest of the flight.' : 'a landing, the rest of the flight.';
  return (
    <Dialog title="End this flight as incomplete?">
      <div className="wp-dialog__body">
        {countdown && <Line banner={countdown} className="wp-banner" />}
        <p>The flight is kept as incomplete, with what was recorded from {formatTime(flight.startedAt)} to {formatTime(i.at)}. You can't resume it afterwards.</p>
        <ul className="wp-limits">
          <li><Icon name="record" /><span><b>Kept:</b> track, times and stages{i.stageBefore && stageName(i.stageBefore) ? ` up to ${stageName(i.stageBefore)}` : ''}.</span></li>
          <li><Icon name="minus" /><span><b>Not there:</b> {missing}</span></li>
          {ask(snapshot)!.consequences.map((sentence) => <li key={sentence}><Icon name="info" /><span>{sentence}</span></li>)}
        </ul>
        <Failed error={answering.error} />
        <Failed error={refused} />
      </div>
      <div className="wp-dialog__actions">
        <button type="button" className="wp-button" disabled={answering.busy} onClick={onKeep}>Keep the flight</button>
        <button type="button" className="wp-button wp-button--primary" disabled={answering.busy} onClick={onEnd}>End as incomplete</button>
      </div>
    </Dialog>
  );
}
