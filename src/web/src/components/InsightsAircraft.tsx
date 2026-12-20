import { blockText, dayText, measure, numberText, plural, ratesText, shareText, untold } from '../insights.ts';
import { REASON_WORDS } from '../score.ts';
import type { Figure, Insights, TypeCard } from '../state.ts';
import { RateChart, TypeRates } from './Chart.tsx';
import { Dash } from './Dash.tsx';
import { Icon } from './Icon.tsx';
import { Panel, type Sub } from './InsightsShell.tsx';
import { HowMeasured } from './Measure.tsx';

/** One outline for every type: wayPoint has no drawing of any particular one. */
const Art = () => (
  <svg className="wp-type-card__art" viewBox="0 0 240 64" aria-hidden="true" focusable="false">
    <path className="wp-type-card__ground" d="M8 59H232" />
    <path d="M30 34 C30 27 44 25 60 25 H190 C204 25 214 30 214 34 C214 39 200 42 184 42 H56 C40 42 30 40 30 34 Z" />
    <path d="M44 26 L34 8 H48 L68 25" />
    <path d="M108 38 L86 54 H100 L142 39" />
    <path d="M120 42 H142 C146 42 146 50 142 50 H120 Z" />
    <circle cx="124" cy="55" r="3" />
    <circle cx="190" cy="55" r="3" />
  </svg>
);

/** What a figure leaves out, under or beside it. */
const NO_FUEL = "wayPoint doesn't read fuel yet";
const noRate = <Dash why="no landing rate recorded" />;
const block = (of: Figure) => (of.value === null ? <Dash why="not recorded" /> : blockText(of.value));

const Left = ({ of }: { of: Figure }) => (untold(of) ? <small data-left="">{` (${untold(of)})`}</small> : null);

const facts = (type: TypeCard) => (
  <>
    <div><dt>Block time</dt><dd>{block(type.blockMinutes)}<Left of={type.blockMinutes} /></dd></div>
    <div><dt>Landings</dt><dd>{type.flights}</dd></div>
    <div><dt>Median landing rate</dt><dd>{type.rate.value === null ? noRate : <>{numberText(type.rate.value)} <small>ft/min</small></>}<Left of={type.rate} /></dd></div>
    <div><dt>Stable by 1,000 ft</dt><dd>{shareText(type.stable)}</dd></div>
  </>
);

const named = (type: TypeCard) => type.name ?? 'Type not told';

export function InsightsAircraft({ view, onSub }: { view: Insights; onSub: (sub: Sub) => void }) {
  const landings = view.types.reduce((n, t) => n + t.rates.length, 0);
  const said = view.types.map((t) => [`${named(t)}: ${plural(t.rates.length, 'landing')}`,
    t.rates.length >= 2 && t.rate.value !== null && `median ${numberText(t.rate.value)}`, untold(t.rate)].filter(Boolean).join(', ') + '.').join(' ');
  const left = view.types.filter((t) => untold(t.rate)).map((t) => `${named(t)}: ${untold(t.rate)}.`).join(' ');
  return (
    <>
      <div className="wp-page__row wp-page__row--3 wp-page__row--stretch wp-page__row--keep">
        {view.types.map((type) => (
          <a className="wp-card wp-card--interactive wp-type-card" href="#" key={type.key} onClick={(e) => { e.preventDefault(); onSub({ tab: 'type', key: type.key }); }}>
            <Art />
            <div>
              <h3 className="wp-type-card__name">{named(type)}</h3>
              <p className="wp-type-card__meta">{`Last flown ${dayText(type.lastFlown, view.today)} · ${plural(type.flights, 'flight')}`}</p>
            </div>
            <dl className="wp-facts">
              {facts(type)}
              <div><dt>Fuel burn against plan</dt><dd data-state="unknown"><Icon name="unknown" />{NO_FUEL}</dd></div>
            </dl>
          </a>
        ))}
      </div>
      <Panel id="landings" title="How you land each type" icon="landing" sub="Every landing on one axis per type. Your own landings only."
        measure={['Landings by type', measure(view, 'Every landing as a dot on one axis per type. The diamond is the median.')]}>
        {landings >= 2
          ? <TypeRates types={view.types} band={view.band} label={said} caption={left || undefined} />
          : <p className="wp-panel__reason">A chart starts with two landings that can be told.</p>}
      </Panel>
    </>
  );
}

export function InsightsType({ view, type }: { view: Insights; type: TypeCard }) {
  // The chart holds the last 20, so what it leaves out is known only over the type's whole figure.
  const unrated = type.rate.of - type.rate.counted;
  const noRateText = unrated > 0 ? `${plural(unrated, 'landing')} on this type without a landing rate.` : undefined;
  return (
    <>
      <div className="wp-page__row wp-page__row--stretch">
        <section className="wp-panel" aria-labelledby="type-title">
          <header className="wp-panel__head">
            <div>
              <h1 className="wp-page__title" id="type-title" tabIndex={-1}>{named(type)}</h1>
              <p className="wp-panel__sub">{`${plural(type.flights, 'flight')} since ${dayText(type.firstFlown, view.today)} · last flown ${dayText(type.lastFlown, view.today)}`}</p>
            </div>
            <div className="wp-panel__tools">
              <HowMeasured id="type-m" title="This type" measure={measure(view, 'Per aircraft type: block hours, landings, the median landing rate and how often you were stable at 1,000 ft.')} />
            </div>
          </header>
          <div className="wp-type-card"><Art /></div>
          <dl className="wp-facts wp-facts--4">{facts(type)}</dl>
        </section>
        <Panel id="fuel" title="Fuel burn against plan" icon="fuel"
          measure={['Fuel', { source: 'Nothing readable', age: 'No reading', method: REASON_WORDS[type.fuelReason], stale: false }]}>
          <p><span className="wp-state" data-state="cant-tell"><Icon name="unknown" />{NO_FUEL}</span></p>
          <p className="wp-panel__reason"><Icon name="unknown" /><span><b>{REASON_WORDS[type.fuelReason]}</b></span></p>
        </Panel>
      </div>
      <div className="wp-page__row wp-page__row--stretch">
        <Panel id="airframes" title="Airframes" icon="plane" measure={['Airframes', measure(view, 'Per airframe: flights, block hours, the median landing rate and the last flight.')]}>
          <table className="wp-table">
            <thead><tr><th>Registration</th><th>Flights</th><th>Block time</th><th>Median landing rate</th><th>Last flown</th><th>Fuel against plan</th></tr></thead>
            <tbody>
              {type.airframes.map((a) => (
                <tr key={a.registration ?? ''}>
                  <td data-label="Registration">{a.registration ?? <Dash why="no registration recorded" />}</td><td data-label="Flights">{a.flights}</td><td data-label="Block time">{block(a.blockMinutes)}<Left of={a.blockMinutes} /></td>
                  <td data-label="Median landing rate">{a.rate.value === null ? noRate : `${numberText(a.rate.value)} ft/min`}<Left of={a.rate} /></td><td data-label="Last flown">{dayText(a.lastFlown, view.today)}</td><td data-label="Fuel against plan" data-state="unknown"><Dash why={NO_FUEL} /></td>
                </tr>
              ))}
            </tbody>
          </table>
        </Panel>
        <Panel id="type-rate" title="Landing rate on this type, last 20" icon="landing"
          measure={['Landing rate', measure(view, 'Vertical speed at main wheel contact, one dot per landing. The line is the rolling median of the last 10.')]}>
          {type.trend.of >= 5 && type.trend.points.length >= 2
            ? <RateChart points={type.trend.points} band={view.band} caption={noRateText}
              label={`Touchdown rate of the last ${plural(type.trend.points.length, 'landing')} on this type, ${ratesText(type.trend.points)}`} />
            : <p className="wp-panel__reason">{`A trend starts with your fifth flight and two landings that can be told.${noRateText ? ` ${noRateText}` : ''}`}</p>}
        </Panel>
      </div>
    </>
  );
}
