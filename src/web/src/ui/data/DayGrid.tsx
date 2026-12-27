import { useState } from 'react';
import { NARROW, type Box } from '../lib/chart.ts';
import { daysOf, lastWeeks, weeksOf } from '../lib/days.ts';
import { Chart, chosenAt, FootWords, sideOf, type Picked, type Signs } from './Chart.tsx';

export interface FlownDay {
  /** "2026-01-09". */
  date: string;
  /** Flights that wayPoint recorded, and sessions that were brought in from elsewhere. */
  flights: number;
  imported: number;
  /** "9 Jan", and what the day holds: "2 flights", "1 flight, 1 imported session". */
  name: string;
  held: string;
}
interface Data {
  from: string;
  to: string;
  days: readonly FlownDay[];
  /** From Monday to Sunday, and from January to December. */
  weekdays: readonly string[];
  months: readonly string[];
  /** The two columns of its table: the day, and what was flown. */
  head: readonly [string, string];
  /** The day whose words stand under the grid. */
  chosen?: string;
  /** One that a phone does not show gives way to the latest. */
  gives?: boolean;
}
export interface DayGridProps extends Omit<Data, 'chosen' | 'gives'> {
  /** The chart in one sentence, with the count of the days that are shown: a phone has the last 26 weeks. */
  label: (days: number) => string;
  signs: { flown: string; imported: string; both: string; more: string };
  press: string;
  /** The way on from the chosen day, to its flights. With one of the two only a press chooses a day. */
  way?: Picked['way'];
  /** The chosen day, where the page keeps it. */
  value?: string | null;
  onPick?: (date: string) => void;
  onOpen?: Picked['onOpen'];
}

/** A phone has half a year. */
const FEW_WEEKS = 26;
/** The largest a day gets, and the words under the grid. */
const LARGE = 18, FOOT = 26;
const lately = (data: Data): Data => { const from = lastWeeks(data.from, data.to, FEW_WEEKS); const days = data.days.filter((d) => d.date >= from); return { ...data, from, days, chosen: data.gives ? days[chosenAt(days.map((d) => ({ id: d.date })), data.chosen)]?.date : data.chosen }; };
const sizeOf = ({ from, to, weekdays }: Data, width: number) => Math.min(LARGE, (width - sideOf(weekdays) + 8) / weeksOf(from, to));
const gapOf = (size: number) => (size > 13 ? 3 : 2);
const edges = ({ weekdays }: Data) => ({ left: sideOf(weekdays) - 8, right: 0, top: 0, bottom: FOOT });
const table = ({ head, days }: Data) => ({ head, rows: days.map((d) => ({ id: d.date, cells: [d.name, d.held] })) });

/** A day with a flight is full, one with an imported session alone is hollow, and one with both is full inside of its edge. A point stands in it for two or more. */
export function Square({ x, y, size, flights, imported }: { x: number; y: number; size: number; flights: number; imported: number }) {
  const edge = imported > 0 ? 1 : 0, inner = edge && flights ? Math.max(3, size / 4) : 0;
  return (
    <>
      <rect className="wl-day-grid__day" data-flown={flights > 0 ? 'yes' : undefined} data-imported={imported > 0 || undefined} x={x + edge} y={y + edge} width={size - 2 * edge} height={size - 2 * edge} rx="3" />
      {inner > 0 && <rect className="wl-day-grid__inside" x={x + inner} y={y + inner} width={size - 2 * inner} height={size - 2 * inner} rx="1" />}
      {flights + imported > 1 && <circle className="wl-day-grid__more" data-flown={flights > 0 ? 'yes' : undefined} cx={x + size / 2} cy={y + size / 2} r={Math.max(1.4, size / 7)} />}
    </>
  );
}

function draw(data: Data, box: Box) {
  const { from, to, weekdays, months } = data, size = sizeOf(data, box.width), gap = gapOf(size), flown = new Map(data.days.map((d) => [d.date, d])), all = daysOf(from, to), chosen = all.find((d) => d.date === data.chosen), at = (week: number) => box.left + week * size;
  // The month stands under the week its first day is in, and under the first week of all.
  const starts = all.filter((d, i) => i === 0 || d.date.endsWith('-01')).map((d) => ({ x: at(d.week), text: months[+d.date.slice(5, 7) - 1] }));
  return (
    <>
      {[0, 2, 4, 6].map((day) => <text className="wl-chart__word" x="0" y={day * size + size / 2 + 3} key={day}>{weekdays[day]}</text>)}
      {all.map((d) => {
        const day = flown.get(d.date);
        return <g key={d.date}><Square x={at(d.week)} y={d.day * size} size={size - gap} flights={day?.flights ?? 0} imported={day?.imported ?? 0} /></g>;
      })}
      {chosen && <rect className="wl-day-grid__chosen" x={at(chosen.week) - 1} y={chosen.day * size - 1} width={size - gap + 2} height={size - gap + 2} rx="4" />}
      {/* The latest asks first. A word stands from its week on. */}
      <FootWords box={{ ...box, height: 7 * size + FOOT }} words={starts.reverse().map((s) => ({ x: s.x + s.text.length * 3.6, text: s.text }))} />
    </>
  );
}

const signsOf = ({ flown, imported, both, more }: DayGridProps['signs']) => ({ days }: Data): Signs => {
  const sign = (text: string, flights: number, sessions: number) => ({ kind: { drawn: <Square x={5} y={1} size={14} flights={flights} imported={sessions} />, air: 4 }, text });
  return [...(days.some((d) => d.flights) ? [sign(flown, 1, 0)] : []), ...(days.some((d) => d.imported) ? [sign(imported, 0, 1)] : []), ...(days.some((d) => d.flights && d.imported) ? [sign(both, 1, 1)] : []), ...(days.some((d) => d.flights + d.imported > 1) ? [sign(more, 2, 0)] : [])];
};

const pointsOf = ({ days }: Data) => days.map((d) => ({ id: d.date, name: d.name, said: `${d.name}: ${d.held}` }));
/** The middle of each day with a flight. The nearest is taken: one square is smaller than a finger. */
function spotsOf(data: Data, box: Box) {
  const size = sizeOf(data, box.width), half = (size - gapOf(size)) / 2, flown = new Set(data.days.map((d) => d.date));
  return daysOf(data.from, data.to).filter((d) => flown.has(d.date)).map((d) => ({ id: d.date, x: box.left + d.week * size + half, y: d.day * size + half }));
}

/** A square for each day, the weeks as columns. A finger, the mouse or the arrows choose a day that was flown, the latest at first: its words stand under the grid. */
export function DayGrid({ label, signs, press, way, value, onPick, onOpen, ...given }: DayGridProps) {
  const [own, setOwn] = useState<string | null>(null), picked = value === undefined ? own : value, { days } = given, chosen = (days.find((d) => d.date === picked) ?? days.at(-1))?.date, pressed = Boolean(way ?? onOpen), data: Data = { ...given, chosen, gives: pressed || undefined };
  return <Chart label={(shown) => label(shown.days.length)} data={data} draw={draw} table={table} short={lately} edges={edges} signs={signsOf(signs)}
    pick={chosen === undefined ? undefined : { of: pointsOf, spots: spotsOf, value: chosen, press, onPick: onPick ?? setOwn, onOpen, way, pressed }}
    height={(width) => Math.ceil(7 * sizeOf(width < NARROW ? lately(data) : data, width)) + FOOT} />;
}
