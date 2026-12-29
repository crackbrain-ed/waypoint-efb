// The page of "How good is the plan?": minutes against the plan, a point a flight, and how close the air time came with the wind and without it.
// The minutes and the middles are the core's (Insights/AnswerPages.cs); here they are counted and get their words.
import { dayText, plural } from '../../insights.ts';
import type { AnswerOf, Insights, PlanOn, PlanPage } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';
import { answerIn } from './answers.ts';
import { lateBy, signed } from './measures.ts';

/** From so many flights on they are counted; under it the last one is said. */
const COUNTED = 5;
/** Minutes that are called close to the planned air time. */
const CLOSE = 2;
export const planWords = { title: 'Against the plan', air: 'Air time', open: 'Open this flight', openLast: 'Open the last flight', tens: 'First ten and last ten' };

const longer = (n: number) => (n ? `${Math.abs(n)} min ${n > 0 ? 'more' : 'less'}` : 'as planned'), later = (n: number) => lateBy(n, 'on time');
const ROWS = [
  ['air', 'Air time', longer], ['taxiOut', 'Taxi out', longer], ['taxiIn', 'Taxi in', longer], ['offBlocks', 'Off blocks', later], ['stand', 'On stand', later],
] as const;

/** `toGo`: the flights whose wind is still to be worked out. */
function airSays(flights: readonly PlanOn[], toGo: number): string[] {
  const known = flights.filter((f) => f.air !== null), calm = known.filter((f) => f.calm !== null), close = (all: (number | null)[]) => all.filter((m) => Math.abs(m!) <= CLOSE).length;
  const last = flights.at(-1), waits = toGo ? `The wind is still being worked out: ${plural(toGo, 'flight')} to go.` : null;
  if (known.length < COUNTED) {
    if (last?.air == null) return ["wayPoint doesn't know the last flight's air time against the plan."];
    const said = `${last.air ? `${longer(last.air)} than planned` : 'As planned'}`;
    if (last.calm === null) return waits ? [`${said}.`, waits] : [`${said}. wayPoint doesn't know how much of it was the wind.`];
    return [`${said}: wind ${signed(last.air - last.calm)}, the rest ${signed(last.calm)}.`];
  }
  const within = `${close(known.map((f) => f.air))} of ${formatNumber(known.length)} flights were at most ${CLOSE} min from the planned air time.`, without = close(calm.map((f) => f.calm));
  if (waits) return [within, waits];
  if (!calm.length) return [within, "wayPoint doesn't know how much of it was the wind."];
  return [within, `With the wind taken out it is ${without}${calm.length < known.length ? ` of the ${formatNumber(calm.length)} whose wind can be compared` : ''}.`];
}

/** "Taxi in 19 of 20": the rows that not every flight has, and how many went to another airport. */
function leftOut(page: PlanPage, { logbook }: Insights): string | null {
  const short = ROWS.flatMap(([id, name]) => { const { count, of, toGo } = page[id]; return count < of ? [`${name} ${count} of ${of}${toGo ? `, ${toGo} still being worked out` : ''}`] : []; });
  const ids = new Set(page.flights.map((f) => f.id)), away = logbook.filter((r) => ids.has(r.id) && r.toReason === 'endedElsewhere').length;
  return short.length ? `Flights wayPoint knows enough about: ${short.join('; ')}.${away ? ` ${plural(away, 'flight')} ended at another airport than planned.` : ''}` : null;
}

interface Minutes { at: number; text: string }
export interface PlanDrawn {
  title: string; note: string | null; says: string[]; open: { id: string; text: string };
  tens: { label: string; figure: string; unit: string; under: string } | null;
  spread: { label: string; words: { plan: string; unit: string }; head: [string, string, string, string]; none: string; signs: Record<'last' | 'each' | 'middle', string>; empty: string; rows: { id: string; name: string; flights: (Minutes | null)[]; middle: Minutes | null }[] };
}
export function planDrawn(page: PlanPage, view: Insights, all = false): PlanDrawn {
  const { flights, form: { first10, last10 } } = page, wind = answerIn(view, 'plan') as AnswerOf<'plan'> | undefined, n = flights.length, last = flights[n - 1], minutes = (at: number | null, say: (n: number) => string): Minutes | null => (at === null ? null : { at, text: say(at) });
  const title = n > 1 ? `${planWords.title}, ${all ? 'all' : 'last'} ${n} flights${view.answers.type === null ? '' : ' with this type'}` : planWords.title, day = last.id === view.logbook[0]?.id ? 'last flight' : dayText(last.date, view.today);
  return {
    title, note: leftOut(page, view), says: airSays(flights, wind?.values?.wind?.toGo ?? 0), open: { id: last.id, text: n > 1 ? planWords.openLast : planWords.open },
    tens: first10 === null || last10.value === null ? null : { label: planWords.tens, figure: `${first10} and ${last10.value}`, unit: 'min', under: 'off the planned air time, the middle of each' },
    spread: {
      label: `${title}, in minutes.`, words: { plan: 'plan', unit: 'min' }, head: ['Measure', 'Last flight', 'Middle', 'Every flight'], none: 'not known',
      signs: { last: day, each: 'each flight', middle: 'the middle' }, empty: "wayPoint doesn't know how any of it compares with the plan.",
      rows: ROWS.map(([id, name, say]) => ({ id, name, flights: flights.map((f) => minutes(f[id], say)), middle: minutes(page[id].value, say) })),
    },
  };
}
