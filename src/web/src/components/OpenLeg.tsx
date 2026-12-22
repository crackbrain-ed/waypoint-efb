import type { CSSProperties } from 'react';
import type { Band } from '../flightBand.ts';
import type { Ends } from '../flightPage.ts';
import type { OpenLeg as Leg } from '../openLeg.ts';
import { formatTime } from '../viewModel.ts';
import { Icon } from './Icon.tsx';
import { LegInstrument } from './LegInstrument.tsx';
import { useChanged, VitalBox } from './VitalBox.tsx';

/** Where the flight is now: the stage with its values, one picture, and the gate that comes next. */
export function OpenLeg({ leg, band, callsign, route, ends, type, letterAt, onDebrief }: {
  leg: Leg; band: Band; callsign: string | null; route: string | null;
  /** The two ends: the city behind the aircraft at the stand. */
  ends: Ends;
  /** The booked aircraft's type; null when nobody knows it. */
  type: string | null;
  /** When the ATIS of the letter in the picture was made. */
  letterAt: string | null;
  /** Null until the flight is saved. */
  onDebrief: (() => void) | null;
}) {
  const marked = useChanged(leg.values);
  const { next } = band;
  const parked = leg.leg === 'onStand';
  const report = !parked && !leg.instrument;
  // Three beside each other on the pass only: in flight a fifth value starts a third row.
  const columns = leg.leg === 'prepare' && leg.values.length > 4 ? 3 : 2;
  return (
    <section className={['ol-open', parked && 'ol-open--parked', report && 'ol-open--report'].filter(Boolean).join(' ')}
      aria-label={`${leg.title}, where you are now`} style={{ '--share': band.share ?? 0 } as CSSProperties}>
      {!parked && (
        <div className="ol-open__line" aria-hidden="true">
          {band.ticks !== null && <span className="ol-open__ticks" data-tone={next?.tone ?? undefined}>{Array.from({ length: band.ticks }, (_, i) => <i key={i} data-five={(i + 1) % 5 === 0 ? '' : undefined} />)}</span>}
          {band.share !== null && <i className="ol-pip" />}
        </div>
      )}
      <div className="ol-open__head">
        {(callsign || route) && <span className="ol-open__id">{callsign && <b>{callsign}</b>}{route && ` ${route}`}</span>}
        <h2 className="ol-open__title"><Icon name={leg.icon} />{leg.title}</h2>
        {leg.say && <p className="ol-open__say" data-warn={leg.warn ? '' : undefined}>{leg.warn && <Icon name={leg.warn === 'storms' ? 'storm' : 'turbulence'} />}{leg.say}</p>}
      </div>
      <div className="ol-values">
        <div className="ol-values__grid">
          {leg.values.map((v, i) => <VitalBox vital={v} key={v.key} alignEnd={i % columns === columns - 1} changed={marked.get(v.key)} />)}
        </div>
        {leg.group && <p className="ol-values__group"><span className="wp-vital__flag">plan</span> {leg.group}</p>}
      </div>
      {leg.instrument && <LegInstrument instrument={leg.instrument} ends={ends} type={type} letterAt={letterAt} />}
      {parked ? (
        <div className="ol-next ol-next--end">
          <span className="ol-kicker">Then</span>
          <span className="ol-next__name">Debrief</span>
          {onDebrief ? <button type="button" className="wp-button wp-button--primary" onClick={onDebrief}>Open the debrief</button>
            : <span className="ol-next__time">Once the flight is saved</span>}
        </div>
      ) : (
        <div className="ol-next" data-soon={next?.soon ? '' : undefined} data-tone={next?.tone ?? undefined}>
          <span className="ol-kicker">Next</span>
          <span className="ol-next__name">{next?.name ?? 'Not known'}</span>
          {next?.when && <span className="ol-next__when" data-long={next.long ? '' : undefined}>{next.when}</span>}
          {/* Off blocks without a time: a plain dash where the countdown stands; the words under it say why. */}
          {next?.id === 'off' && !next.at && <span className="ol-next__when" data-none="" aria-hidden="true">-</span>}
          {next && (
            <span className="ol-next__time">
              {next.at && <time dateTime={next.at}>{formatTime(next.at)}</time>} {next.note}
              {next.distance && <span className="ol-next__sub">{next.distance}</span>}
            </span>
          )}
        </div>
      )}
    </section>
  );
}
