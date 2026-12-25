import { blockText, dayText, hoursText, measure, monthWord, numberText, plural, rateTrend, ratesText, RUN_RULE, shareText, untold } from '../insights.ts';
import type { Band, Insights, LandingSquare } from '../state.ts';
import { Bars, Figure, RateChart, ScoreChart } from './Chart.tsx';
import { Milestones } from './InsightsHome.tsx';
import { Panel } from './InsightsShell.tsx';
import { usePopup } from '../usePopups.ts';
import { Icon } from './Icon.tsx';
import { Measure } from './Measure.tsx';
import type { Measure as Told } from '../flightScreen.ts';

/** A figure that opens how it was worked out. */
export function Tile({ id, icon, label, value, unit, words, note, told }: {
  icon: string; id: string; label: string;
  /** Null where nothing of it was recorded. */
  value: string | null; unit?: string; words?: boolean; note?: string; told: Told;
}) {
  const popups = usePopup();
  return (
    <div className="wp-vital">
      <span className="wp-anchor">
        <button type="button" className="wp-vital__main" aria-expanded={popups.open === id} aria-controls={id} onClick={() => popups.toggle(id)}>
          <span className="wp-vital__label"><Icon name={icon} />{label}</span>
          <span className={words || value === null ? 'wp-vital__value wp-vital__value--words' : 'wp-vital__value'}>{value ?? 'Not recorded'}{unit && value !== null && <span className="wp-vital__unit">{unit}</span>}</span>
          <span className="wp-visually-hidden">. How measured</span>
        </button>
        <Measure id={id} title={label} measure={told} />
      </span>
      {note && <p className="wp-vital__plan">{note}</p>}
    </div>
  );
}

/** Stable, not yet and not judged: three looks, and words for each column. */
const state = (ok: boolean | null) => (ok === true ? 'stable' : ok === null ? 'unknown' : undefined);
const said = (ok: boolean | null) => (ok === true ? 'stable' : ok === null ? 'not judged' : 'not yet stable');

function Squares({ squares, today }: { squares: LandingSquare[]; today: string }) {
  return (
    <>
      <div className="wp-squares-wrap">
        <div className="wp-squares__labels" aria-hidden="true"><span>1,000 ft</span><span>500 ft</span></div>
        <ol className="wp-squares">
          {squares.map((s, i) => (
            <li className="wp-squares__item" data-now={s.latest ? '' : undefined} key={i}>
              <span className="wp-squares__sq" data-state={state(s.high)} />
              <span className="wp-squares__sq" data-state={state(s.low)} />
              <span className="wp-visually-hidden">{`${dayText(s.date, today)}: ${said(s.high)} at 1,000 ft, ${said(s.low)} at 500 ft`}</span>
            </li>
          ))}
        </ol>
      </div>
      <ul className="wp-legend">
        <li className="wp-legend__item"><span className="wp-squares__sq" data-state="stable" />Stable</li>
        <li className="wp-legend__item"><span className="wp-squares__sq" />Not yet stable</li>
        <li className="wp-legend__item"><span className="wp-squares__sq" data-state="unknown" />Not judged</li>
      </ul>
    </>
  );
}

function Calendar({ calendar }: { calendar: Insights['you']['calendar'] }) {
  const flown = new Map(calendar.days.map((d) => [d.date, d]));
  const from = Date.parse(`${calendar.from}T00:00:00Z`);
  const lead = (new Date(from).getUTCDay() + 6) % 7;
  const count = Math.round((Date.parse(`${calendar.to}T00:00:00Z`) - from) / 86_400_000) + 1;
  const days = Array.from({ length: count }, (_, i) => new Date(from + i * 86_400_000).toISOString().slice(0, 10));
  const [left, top, step] = [34, 20, 17];
  const week = (i: number) => left + Math.floor((lead + i) / 7) * step;
  const row = (i: number) => top + ((lead + i) % 7) * step;
  const imported = calendar.days.some((d) => d.imported > 0);
  // What a day holds, the imported part named.
  const held = (d: { flights: number; imported: number }) => [d.flights > 0 && plural(d.flights, 'flight'),
    d.imported > 0 && `${plural(d.imported, 'session')} imported from VATSIM`].filter(Boolean).join(', ');
  const named = calendar.days.map((d) => `${dayText(d.date, calendar.to)}${d.imported > 0 ? ` (${held(d)})` : d.flights > 1 ? ` (${d.flights} flights)` : ''}`).join(', ');
  return (
    <Figure size=" wp-chart--fit" label={`${plural(calendar.days.length, 'day')} with a flight${imported ? ' or an imported session' : ''} since ${dayText(calendar.from, calendar.to)}${named ? `: ${named}` : ''}.`}
      box={[week(count - 1) + step, top + 7 * step]} keys={[
        { label: 'A day you flew', swatch: <rect className="wp-chart__day" data-flights="1" x="4" y="0" width="12" height="12" rx="3" /> },
        { label: 'Two flights', swatch: <><rect className="wp-chart__day" data-flights="2" x="4" y="0" width="12" height="12" rx="3" /><circle className="wp-chart__day-dot" cx="10" cy="6" r="2" /></> },
      ]}>
      {days.map((date, i) => date.endsWith('-01') && <text className="wp-chart__tick wp-chart__tick--words" x={week(i)} y="12" key={date}>{monthWord(date)}</text>)}
      {[0, 2, 4, 6].map((day) => <text className="wp-chart__tick wp-chart__tick--words" x="0" y={top + day * step + 12} key={day}>{DAYS[day]}</text>)}
      {days.map((date, i) => {
        const day = flown.get(date);
        const n = day ? day.flights + day.imported : 0;
        return (
          <g key={date}>
            <rect className="wp-chart__day" data-flights={Math.min(n, 2)} x={week(i)} y={row(i)} width="15" height="15" rx="3">
              {day && n > 0 && <title>{`${dayText(date, calendar.to)}: ${held(day)}`}</title>}
            </rect>
            {n > 1 && <circle className="wp-chart__day-dot" cx={week(i) + 7.5} cy={row(i) + 7.5} r="3" />}
          </g>
        );
      })}
    </Figure>
  );
}

const DAYS = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'];

function Hours({ hours }: { hours: Insights['you']['hours'] }) {
  const columns = Array.from({ length: Math.ceil((hours.lastHour - hours.firstHour) / 2) }, (_, i) => hours.firstHour + i * 2);
  const count = (c: { flights: number; imported: number }) => c.flights + c.imported;
  const most = Math.max(1, ...hours.cells.map(count));
  const imported = hours.cells.some((c) => c.imported > 0) ? ', imported sessions by the hour they began' : '';
  const clock = (hour: number) => String(hour).padStart(2, '0');
  const used = [...hours.cells].sort((a, b) => a.weekday - b.weekday || a.hour - b.hour)
    .map((c) => `${DAYS[c.weekday]} ${clock(c.hour)} to ${clock(c.hour + 2)}: ${count(c)}${c.imported ? ` (${c.imported} imported)` : ''}`).join('; ');
  return (
    <Figure size=" wp-chart--fit" label={`Flights by weekday and local hour of Start${imported}. ${used || 'No flight with a Start'}.`}
      caption={`Flights by weekday and local hour of Start${imported}, in two hour blocks.${hours.noStart ? ` ${plural(hours.noStart, 'flight')} without a Start.` : ''}`}
      box={[36 + columns.length * 38, 20 + 7 * 24]}>
        {columns.map((hour, x) => <text className="wp-chart__tick" x={36 + x * 38 + 18} y="12" textAnchor="middle" key={hour}>{String(hour).padStart(2, '0')}</text>)}
        {DAYS.map((day, y) => (
          <g key={day}>
            <text className="wp-chart__tick wp-chart__tick--words" x="0" y={20 + y * 24 + 15}>{day}</text>
            {columns.map((hour, x) => {
              const cell = hours.cells.find((c) => c.weekday === y && c.hour === hour);
              const n = cell ? count(cell) : 0;
              return (
                <g key={hour}>
                  <rect className="wp-chart__cell" data-level={n ? Math.ceil((n / most) * 4) : 0} x={36 + x * 38} y={20 + y * 24} width="36" height="22" rx="3" />
                  {n > 0 && <text className="wp-chart__cell-n" x={36 + x * 38 + 18} y={20 + y * 24 + 15} textAnchor="middle">{n}</text>}
                </g>
              );
            })}
          </g>
        ))}
    </Figure>
  );
}

/** The landing and flight scores over the last flights. */
function Scores({ view }: { view: Insights }) {
  const { scores } = view.home;
  const latest = scores.at(-1);
  const label = `Landing score and flight score for the last ${plural(scores.length, 'flight')}.`
    + (latest?.landing != null ? ` The latest landing: ${latest.landing}.` : '')
    + (latest?.flight != null ? ` Its flight score: ${latest.flight}.` : '');
  const ready = view.flights >= 5 && scores.filter((s) => s.landing !== null).length >= 2;
  return (
    <Panel id="scores" title={ready ? 'Your scores, last 20 flights' : 'Your scores'} icon="insights"
      sub={ready ? 'Each score comes from its parts. Open a flight to see them.' : 'A score starts with your fourth flight on a type. Until then, the parts.'}
      measure={['Scores', measure(view, 'The landing score and the flight score of each flight, with the rolling median of the last 5. Flights without a score are not drawn.', { footer: true })]}>
      {ready ? <ScoreChart points={scores} label={label} />
        : <p className="wp-panel__reason">{view.flights < 5 ? `Trends after 5 flights. You have ${view.flights}.` : 'Scores start with your fourth flight on a type.'}</p>}
    </Panel>
  );
}

export function InsightsYou({ view }: { view: Insights }) {
  const { you, today, band, imported } = view;
  const counted = (method: string) => measure(view, method);
  const both = (method: string) => measure(view, method, { imported: true });
  // Before the first flight only what counts an import is drawn.
  const flew = view.flights > 0;
  const sessions = imported ? ' Sessions imported from VATSIM count here too.' : '';
  const logbook = 'Counted from your own logbook. Hours are block time, off blocks to on blocks.';
  const rate = rateTrend(you.rate.last10.value, you.rate.first10);
  const goal = view.coaching.goals.find((g) => g.id === 'rate');
  const goalBand: Band | null = goal?.from != null && goal.to != null ? { from: goal.from, to: goal.to } : null;
  const trendReady = view.flights >= 5 && you.trend.points.length >= 2;
  const months = you.byAircraft.months.map(monthWord);
  const series = you.byAircraft.series.map((s) => ({ name: s.other ? 'Other types' : s.name ?? 'Type not told', values: s.minutes.map((m) => m / 60) }));
  const monthly = you.byAircraft.series.map((s, n) => {
    const flown = s.minutes.flatMap((m, i) => (m > 0 ? [`${months[i]} ${blockText(m)}`] : []));
    return flown.length ? `${series[n].name}: ${flown.join(', ')}.` : '';
  }).filter(Boolean).join(' ');
  const noBlock = you.blockMinutes.of - you.blockMinutes.counted;
  const noRate = you.trend.of - you.trend.points.length;
  const noRateText = noRate > 0 ? `${plural(noRate, 'landing')} without a landing rate.` : undefined;
  const lately = hoursText(you.latelyMinutes);
  return (
    <>
      <div className="wp-stats">
        <Tile id="t-flights" icon="logbook" label="Flights" value={String(view.flights)} told={both(logbook)}
          note={[you.since && `since ${dayText(you.since, today)}`,
            imported ? `${imported.online.online} of ${imported.online.of} online, ${imported.sessions} of them imported from VATSIM`
              : you.online > 0 && `${you.online} online`,
            you.scenarioUnknown > 0 && `${you.scenarioUnknown} not recorded`].filter(Boolean).join(', ')} />
        {imported && (
          <Tile id="t-online" icon="import" label="Online hours" value={hoursText(imported.onlineMinutes)} unit="h" note="Imported from VATSIM, not block time"
            told={both(`The time connected of the sessions imported from VATSIM, without those wayPoint recorded as flights. Method ${imported.method}.`)} />
        )}
        {flew && <>
        <Tile id="t-block" icon="timer" label="Block time" value={you.blockMinutes.value === null ? null : hoursText(you.blockMinutes.value)} unit="h"
          told={counted(logbook)}
          note={[lately !== '0' && `${lately} h since ${dayText(you.latelySince, today)}`, untold(you.blockMinutes)].filter(Boolean).join(', ')} />
        <Tile id="t-rate" icon="landing" label="Landing rate, last 10" value={you.rate.last10.value === null ? null : numberText(you.rate.last10.value)} unit="ft/min"
          told={counted('The median of the vertical speed at main wheel contact over your last 10 landings.')}
          note={[you.rate.last10.value !== null && (rate ? `the median; ${rate}` : `the median of ${plural(you.rate.last10.counted, 'landing')}`),
            untold(you.rate.last10)].filter(Boolean).join(', ')} />
        <Tile id="t-stable" icon="ok" label="Stable by 1,000 ft" words value={you.stable.judged ? `${you.stable.stable} of ${you.stable.judged}` : shareText(you.stable)}
          told={counted('Each approach is judged at 1,000 ft and at 500 ft above the field: speed by its trend, sink rate, configuration, path.')}
          note={`of your last approaches${you.stable.cantTell ? `; ${you.stable.cantTell} not judged` : ''}`} />
        </>}
        <Tile id="t-airports" icon="globe" label="Airports" value={String(you.airports)} told={both(logbook)}
          note={imported && imported.airports > 0 ? `${imported.airports} only filed, imported from VATSIM` : undefined} />
      </div>
      {flew && <>
      <Panel id="rate" title="Landing rate, every landing" icon="landing"
        sub="A dot per landing. Anywhere in the band is a good landing; softer is not better."
        measure={['Landing rate', measure(view, `Vertical speed at main wheel contact, one dot per landing. The line is the rolling median of the last 10, from the fifth landing. The band is ${band.from} to ${band.to} ft/min.`,
          { age: plural(you.trend.points.length, 'landing') })]}>
        {trendReady ? (
          <RateChart points={you.trend.points} band={band} goal={goalBand} caption={noRateText}
            label={`Touchdown rate of ${plural(you.trend.points.length, 'landing')}, ${ratesText(you.trend.points)}${rate ? ` The last 10: ${numberText(you.rate.last10.value!)} ft/min; ${rate}.` : ''}`} />
        ) : <p className="wp-panel__reason">{`A trend starts with your fifth flight and two landings that can be told.${noRateText ? ` ${noRateText}` : ''}`}</p>}
        {you.rate.rangeFrom !== null && you.rate.rangeTo !== null && (
          <p className="wp-panel__sub">{`Your own range: ${numberText(you.rate.rangeFrom)} to ${numberText(you.rate.rangeTo)} ft/min, the middle half of your last 20.`}</p>
        )}
      </Panel>
      <Scores view={view} />
      <Panel id="stable" title="Stable approaches, last 20" icon="landing" sub="One column per approach, oldest first. The latest is underlined."
        measure={['Stable approaches', measure(view, `Each approach is judged at 1,000 ft and at 500 ft above the field. Dashed means not judged.${you.stable.judged ? ` ${shareText(you.stable)} were stable at 1,000 ft.` : ''}`)]}>
        <Squares squares={you.squares} today={today} />
      </Panel>
      </>}
      <div className="wp-page__row wp-page__row--wide">
        <Panel id="calendar" title="When you flew" icon="calendar" sub={`${plural(you.calendar.days.length, 'day')} with a flight in the last year${imported ? ', imported sessions included' : ''}.`}
          measure={['Calendar', both(`One square per day, filled on a day you flew, with a dot for two flights.${sessions}`)]}>
          <Calendar calendar={you.calendar} />
        </Panel>
        <Panel id="hours" title="Your usual hours" icon="timer"
          measure={['Usual hours', both(`Flights counted by weekday and by the local hour you pressed Start.${sessions}`)]}>
          <Hours hours={you.hours} />
        </Panel>
      </div>
      {flew && <div className="wp-page__row wp-page__row--wide wp-page__row--stretch">
        <Panel id="shelf" title="Milestones" icon="star" sub="Firsts, streaks and round numbers, from your own logbook."
          measure={['Milestones', measure(view, `Firsts, streaks and round numbers from your own logbook. ${RUN_RULE}`)]}>
          <Milestones items={you.milestones} today={today} next={you.next} />
        </Panel>
        <Panel id="by-aircraft" title="Hours by aircraft" icon="plane" sub="Block hours per month."
          measure={['Hours by aircraft', measure(view, 'Block hours per month, off blocks to on blocks, split by aircraft type.')]}>
          {you.blockMinutes.counted >= 2 ? (
            <Bars stacked label={`Block hours per month over the last 12 months, by aircraft type. ${monthly || 'None in these months.'}`} slots={months} series={series}
              caption={noBlock ? `${plural(noBlock, 'flight')} in your logbook ${noBlock === 1 ? 'has' : 'have'} no block time that can be told.` : undefined} />
          ) : <p className="wp-panel__reason">A chart starts with two flights whose block time can be told.</p>}
        </Panel>
      </div>}
    </>
  );
}
