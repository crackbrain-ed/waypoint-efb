import { compareButton, summaryFacts } from '../realFlight.ts';
import type { RealDebrief } from '../state.ts';
import { cleared, known, NOT_IN_DATA, NOT_KEPT } from '../twin.ts';
import { Dash } from './Dash.tsx';
import { DistanceProfile } from './DistanceProfile.tsx';
import { Icon } from './Icon.tsx';

/** The real flight of the booked route: its summary while it is kept, the cost of the comparison, and what it says. */
export function RealFlightPanel({ real, busy, onCompare }: { real: RealDebrief; busy: boolean; onCompare: () => void }) {
  const gone = cleared(real);
  const button = gone ? null : compareButton(real);
  const facts = summaryFacts(real.summary);
  const who = gone ? NOT_KEPT : known([['number', real.number], ['type', real.type]]);
  return (
    <section className="wp-panel" aria-labelledby="real-title">
      <header className="wp-panel__head">
        <div>
          <h2 className="wp-panel__title" id="real-title"><Icon name="plane" />The real flight</h2>
          <p className="wp-panel__sub">{real.outcome === 'none' ? 'No real flight on this route was found.' : who}</p>
        </div>
      </header>
      {facts.length > 0 && (
        <dl className="wp-facts" aria-label="The real flight">
          {facts.map((fact) => (
            <div key={fact.name}>
              <dt>{fact.name}</dt>
              <dd data-state={fact.value === null ? 'unknown' : undefined}>{fact.value ?? <Dash why={NOT_IN_DATA} />}</dd>
            </div>
          ))}
        </dl>
      )}
      {button && (
        <div className="wp-panel__tools">
          <button type="button" className="wp-button wp-button--sm" disabled={busy || button.disabled} onClick={onCompare}>{button.label}</button>
          {button.reason && <p className="wp-panel__reason"><Icon name="unknown" /><span>{button.reason}</span></p>}
        </div>
      )}
      {real.lines.length > 0 && (
        <ul className="wp-real-lines" aria-label="How your flight differed">
          {/* A flight stored before 1.0.8 keeps its old words. */}
          {real.lines.map((line) => <li key={line.topic}>{line.words.replaceAll("can't tell", 'not known')}</li>)}
        </ul>
      )}
      {real.profile && <DistanceProfile profile={real.profile} />}
      {real.attribution && <p className="wp-panel__sub">{real.attribution}</p>}
    </section>
  );
}
