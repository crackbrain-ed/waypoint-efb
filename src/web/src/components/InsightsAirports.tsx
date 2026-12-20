import { againstPlan, blockText, dayText, measure, numberText, plural, shareText, untold } from '../insights.ts';
import type { AirportStats, Insights, RouteStats } from '../state.ts';
import { Bars, RouteMap } from './Chart.tsx';
import { Dash } from './Dash.tsx';
import { Icon } from './Icon.tsx';
import { Panel, type Sub } from './InsightsShell.tsx';
import { Tile } from './InsightsYou.tsx';
import { AirportName } from './AirportSuggest.tsx';

export const AirportCode = ({ code, why = 'airport not recorded' }: { code: string | null; why?: string }) => (
  <span className="wp-airport wp-airport--sm"><span className="wp-airport__code">{code ?? <Dash why={why} />}</span><AirportName code={code} /></span>
);

export function Route({ from, to }: { from: string | null; to: string | null }) {
  return (
    <span className="wp-route" role="group" aria-label={`${from ?? 'airport not recorded'} to ${to ?? 'airport not recorded'}`}>
      <AirportCode code={from} />
      <span className="wp-route__leg"><span className="wp-visually-hidden">to</span><Icon name="route-plane" /></span>
      <AirportCode code={to} />
    </span>
  );
}

const filed = (imported: number) => (imported > 0 ? `${plural(imported, 'session')} filed, imported from VATSIM` : '');

const beside = (text: string) => (text ? ` (${text})` : '');

function Routes({ view }: { view: Insights }) {
  const row = (r: RouteStats) => (
    <tr key={`${r.a} ${r.b}`}>
      <td data-label="Route">{r.local ? <><AirportCode code={r.a} /> local</> : <Route from={r.a} to={r.b} />}</td>
      <td data-label="Flights" data-num="">{r.flights}</td>
      <td data-label="Median block time" data-num="">
        {r.blockMinutes.value === null ? <Dash why="not recorded" /> : <>{blockText(r.blockMinutes.value)}{beside(untold(r.blockMinutes))}</>}
        <span className="wp-table__note">{againstPlan(r.againstPlan.value)}{r.againstPlan.value !== null && beside(untold(r.againstPlan))}</span>
      </td>
    </tr>
  );
  return (
    <Panel id="routes" title="Routes flown most" icon="route-plane" sub="Both directions together."
      measure={['Routes', measure(view, 'Flights per pair of airports in both directions, and the median block time against the plan\'s.')]}>
      <table className="wp-table">
        <thead><tr><th>Route</th><th>Flights</th><th>Median block time</th></tr></thead>
        <tbody>{view.airports.routes.map(row)}</tbody>
      </table>
    </Panel>
  );
}

export function InsightsAirports({ view, onSub }: { view: Insights; onSub: (sub: Sub) => void }) {
  const { airports } = view;
  // A route is drawn when both ends have recorded positions.
  const placed = new Set(airports.places.map((p) => p.code));
  const drawn = airports.routes.filter((r) => !r.local && placed.has(r.a) && placed.has(r.b));
  const undrawn = airports.routes.filter((r) => !r.local).length - drawn.length;
  const visited = airports.airports.filter((a) => a.flights > 0).length;
  return (
    <>
      {drawn.length > 0 ? (
        <div className="wp-page__row wp-page__row--wide wp-page__row--stretch">
          <Panel id="map" title="Where you have flown" icon="globe"
            sub={`${plural(visited, 'airport')}. A heavier arc is a route flown more often; the number is the flights.${undrawn ? ` ${plural(undrawn, 'route')} without recorded positions ${undrawn === 1 ? 'is' : 'are'} not on the map.` : ''}`}
            measure={['Route map', measure(view, 'Each airport stands at the positions your own flights recorded there, on a plain grid of latitude and longitude. One arc per pair of airports, heavier the more often you flew it.')]}>
            <RouteMap view={airports} label={drawn.map((r) => `${r.a} to ${r.b}: ${plural(r.flights, 'flight')}.`).join(' ')} />
          </Panel>
          <Routes view={view} />
        </div>
      ) : view.flights > 0 && <Routes view={view} />}
      <Panel id="airport-list" title="Airports" icon="runway">
        <div>
          {airports.airports.map((a) => (
            <a className="wp-list-row wp-list-row--interactive" href="#" key={a.code} onClick={(e) => { e.preventDefault(); onSub({ tab: 'airport', key: a.code }); }}>
              <span className="wp-list-row__lead"><Icon name="runway" /></span>
              <span className="wp-list-row__main">
                <span className="wp-list-row__title">{a.code}</span>
                <span className="wp-list-row__meta">
                  {[(a.visits > 0 || a.flights > 0 || !a.imported) && `${plural(a.visits, 'visit')}, ${plural(a.flights, 'flight')}`, filed(a.imported)].filter(Boolean).join(', ')}
                </span>
              </span>
              <span />
              <span className="wp-list-row__trail"><Icon name="chevron-right" /></span>
            </a>
          ))}
        </div>
      </Panel>
    </>
  );
}

export function InsightsAirport({ view, airport }: { view: Insights; airport: AirportStats }) {
  const timed = (value: number | null, way: 'in' | 'out') => (value === null ? `${way} not recorded` : `${Math.round(value)} min ${way}`);
  const left = [untold(airport.taxiIn) && `in: ${untold(airport.taxiIn)}`, untold(airport.taxiOut) && `out: ${untold(airport.taxiOut)}`]
    .filter(Boolean).join(', ');
  const times = airport.log.filter((v) => v.in !== null || v.out !== null).length;
  const visits = airport.log.map((v) => `${dayText(v.date, view.today)}: ${timed(v.in, 'in')}, ${timed(v.out, 'out')}`).join('; ');
  const source = (method: string) => measure(view, method);
  return (
    <>
      <div className="wp-page__row wp-page__row--stretch">
        <article className="wp-city-card">
          <div className="wp-city-card__body">
            <div className="wp-city-card__head">
              <p className="wp-city-card__kind">
                <Icon name="landing" />
                {airport.visits === 0 && airport.flights === 0 && airport.imported > 0 ? 'No recorded visit'
                  : `${plural(airport.visits, 'visit')}${airport.firstVisit ? `, first on ${dayText(airport.firstVisit, view.today)}` : ''}`}
              </p>
              {airport.imported > 0 && <p className="wp-city-card__kind"><Icon name="import" />{filed(airport.imported)}</p>}
              <h1 className="wp-city-card__city" tabIndex={-1}>{airport.code}</h1>
            </div>
          </div>
        </article>
        <section className="wp-panel" aria-label={`Your figures at ${airport.code}`}>
          <div className="wp-stats wp-stats--sm">
            <Tile id="a-rate" icon="vertical-speed" label="Median landing rate" value={airport.rate.value === null ? null : numberText(airport.rate.value)} unit="ft/min" note={[airport.rate.value !== null && plural(airport.rate.counted, 'landing'), untold(airport.rate)].filter(Boolean).join(', ')}
              told={source('A visit is a landing there. The landing rate is the median of your landings at that airport.')} />
            <Tile id="a-stable" icon="target" label="Stable by 1,000 ft" words value={shareText(airport.stable)} note="approaches here"
              told={source('Each approach is judged at 1,000 ft above the field.')} />
            <Tile id="a-in" icon="timer" label="Taxi in, median" value={airport.taxiIn.value === null ? null : String(Math.round(airport.taxiIn.value))} unit="min" note={[timed(airport.taxiOut.value, 'out'), left].filter(Boolean).join(', ')}
              told={source('Taxi in is landing to on blocks. Taxi out is off blocks to take-off.')} />
          </div>
        </section>
      </div>
      <Panel id="taxi" title="Taxi times here" icon="timer" sub={`Median ${timed(airport.taxiIn.value, 'in')}, ${timed(airport.taxiOut.value, 'out')}${left ? `; ${left}` : ''}.`}
        measure={['Taxi times', source('Taxi in is landing to on blocks. Taxi out is off blocks to take-off.')]}>
        {times >= 2 ? (
          <Bars label={`Taxi in and out in minutes for ${plural(airport.log.length, 'visit')}. ${visits}.`} slots={airport.log.map((v) => dayText(v.date, view.today))}
            series={[{ name: 'Taxi in', values: airport.log.map((v) => v.in) }, { name: 'Taxi out', values: airport.log.map((v) => v.out) }]} />
        ) : <p className="wp-panel__reason">A chart starts with two visits whose taxi times can be told.</p>}
      </Panel>
    </>
  );
}
