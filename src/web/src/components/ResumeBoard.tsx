import type { Snapshot } from '../state.ts';
import { altitudeText, degreesText, formatNumber, formatTime, positionText, simNotLinkedYet } from '../viewModel.ts';
import { Icon } from './Icon.tsx';

export function lastPosition(snapshot: Snapshot): string | null {
  const seen = snapshot.flight?.interruption?.lastSeen;
  return seen && seen.latitude !== null && seen.longitude !== null ? positionText(seen.latitude, seen.longitude) : null;
}

function Seen({ lead, icon, label, value, line }: { lead?: boolean; icon: string; label: string; value: { text: string; unit?: string } | null; line?: string }) {
  return (
    <div className={lead ? 'wp-vital wp-vital--lead' : 'wp-vital'} data-state={value ? undefined : 'unknown'}>
      <span className="wp-vital__label"><Icon name={icon} />{label}</span>
      <span className={lead && value ? 'wp-vital__value wp-vital__value--words' : 'wp-vital__value'}>
        {value ? <>{value.text}{value.unit && <span className="wp-vital__unit">{value.unit}</span>}</>
          : <span className="wp-vital__flag"><Icon name="unknown" />Not recorded</span>}
      </span>
      {line && <p className="wp-vital__plan">{line}</p>}
    </div>
  );
}

function Step({ order, state, icon, name, note }: { order: number; state: string; icon: string; name: string; note: string }) {
  return (
    <li className="wp-flow-step" data-state={state}>
      <span className="wp-flow-step__order">{order}</span>
      <span className="wp-flow-step__icon"><Icon name={icon} /></span>
      <span className="wp-flow-step__text">
        <span className="wp-flow-step__name">{name}</span>
        <span className="wp-flow-step__note">{note}</span>
      </span>
    </li>
  );
}

/** Where the aircraft was, and the three things that happen next. */
export function ResumeBoard({ snapshot }: { snapshot: Snapshot }) {
  const { sim } = snapshot;
  const interruption = snapshot.flight!.interruption!;
  const seen = interruption.lastSeen;
  const position = lastPosition(snapshot);
  const running = sim.state !== 'off';
  const loading = simNotLinkedYet(snapshot);
  const name = sim.name ?? 'MSFS';
  const line = seen
    ? `${formatTime(seen.at)}.${seen.groundSpeedKt === null ? '' : ` Ground speed was ${formatNumber(seen.groundSpeedKt)} kt.`}`
    : 'wayPoint has no reading from before.';
  return (
    <>
      <section className="wp-now-band" aria-label="Where the aircraft was last seen">
        <Seen lead icon="map-pin" label="Last position" value={position ? { text: position } : null} line={line} />
        <Seen icon="altitude" label="Level" value={seen ? altitudeText(seen.pressureAltitudeFt, seen.altitudeFt) : null} />
        <Seen icon="heading" label="Heading" value={seen?.headingMagneticDeg == null ? null : { text: degreesText(seen.headingMagneticDeg) }} />
      </section>
      <ol className="wp-flow-steps" aria-label="Resume, in order">
        <Step order={1} state={running ? 'verified' : 'needs-you'} icon={running ? 'ok' : loading ? 'hourglass' : 'hand'}
          name={running ? `${name} is running` : loading ? `${name} isn't connected yet` : `Start ${name}`}
          note={running ? `Since ${formatTime(sim.since)}` : 'wayPoint keeps listening for it.'} />
        <Step order={2} state={running ? 'needs-you' : 'pending'} icon="hand" name="Load your aircraft at the last position"
          note="On the sim's world map: set the position, level and heading above. wayPoint can't do this for you." />
        <Step order={3} state="pending" icon="record" name="Recording picks up by itself"
          note={`The time from ${formatTime(interruption.at)} stays marked not recorded`} />
      </ol>
    </>
  );
}
