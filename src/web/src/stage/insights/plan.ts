// The page of "How good is the plan?": minutes against the plan, a point a flight, and how close the air time came with the wind and without it.
// The minutes and the middles are the core's (Insights/AnswerPages.cs); here they are counted and get their words.
import { dayText } from '../../insights.ts';
import type { Insights, PlanOn, PlanPage } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';
import { lateBy, signed } from './measures.ts';

/** From so many flights on they are counted; under it the last one is said. */
const COUNTED = 5;
/** Minutes that are called close to the planned air time. */
const CLOSE = 2;
export const planWords = { title: 'Against the plan', air: 'Air time', open: 'Open this flight', openLast: 'Open the last flight' };

const longer = (n: number) => (n ? `${Math.abs(n)} min ${n > 0 ? 'more' : 'less'}` : 'as planned'), later = (n: number) => lateBy(n, 'on time');
const ROWS = [
  ['air', 'Air time', longer], ['taxiOut', 'Taxi out', longer], ['taxiIn', 'Taxi in', longer], ['offBlocks', 'Off blocks', later], ['stand', 'On stand', later],
] as const;

function airSays(flights: readonly PlanOn[]): string[] {
  const known = flights.filter((f) => f.air !== null), calm = known.filter((f) => f.calm !== null), close = (all: (number | null)[]) => all.filter((m) => Math.abs(m!) <= CLOSE).length;
  const last = flights.at(-1);
  if (known.length < COUNTED) {
    if (last?.air == null) return ["The last flight's air time against the plan can't be told."];
    const said = `${last.air ? `${longer(last.air)} than planned` : 'As planned'}`;
    if (last.calm === null) return [`${said}. How much of it was the wind can't be told.`];
    return [`${said}: wind ${signed(last.air - last.calm)}, the rest ${signed(last.calm)}.`];
  }
  const within = `${close(known.map((f) => f.air))} of ${formatNumber(known.length)} flights were at most ${CLOSE} min from the planned air time.`, without = close(calm.map((f) => f.calm));
  if (!calm.length) return [within, "How much of it was the wind can't be told."];
  return [within, `With the wind taken out it is ${without}${calm.length < known.length ? ` of the ${formatNumber(calm.length)} whose wind can be compared` : ''}.`];
}

/** "Taxi in 19 of 20": the rows that not every flight has. */
function leftOut(page: PlanPage): string | null {
  const short = ROWS.flatMap(([id, name]) => { const { count, of, toGo } = page[id]; return count < of ? [`${name} ${count} of ${of}${toGo ? `, ${toGo} still being worked out` : ''}`] : []; });
  return short.length ? `Flights that can be told: ${short.join('; ')}.` : null;
}

interface Minutes { at: number; text: string }
export interface PlanDrawn {
  title: string; note: string | null; says: string[]; open: { id: string; text: string };
  spread: { label: string; words: { plan: string; unit: string }; head: [string, string, string, string]; none: string; signs: Record<'last' | 'each' | 'middle', string>; empty: string; rows: { id: string; name: string; flights: (Minutes | null)[]; middle: Minutes | null }[] };
}
export function planDrawn(page: PlanPage, view: Insights): PlanDrawn {
  const { flights } = page, n = flights.length, last = flights[n - 1], minutes = (at: number | null, say: (n: number) => string): Minutes | null => (at === null ? null : { at, text: say(at) });
  const title = n > 1 ? `${planWords.title}, last ${n} flights${view.answers.type === null ? '' : ' with this type'}` : planWords.title, day = last.id === view.logbook[0]?.id ? 'last flight' : dayText(last.date, view.today);
  return {
    title, note: leftOut(page), says: airSays(flights), open: { id: last.id, text: n > 1 ? planWords.openLast : planWords.open },
    spread: {
      label: `${title}, in minutes.`, words: { plan: 'plan', unit: 'min' }, head: ['Measure', 'Last flight', 'Middle', 'Every flight'], none: 'not known',
      signs: { last: day, each: 'each flight', middle: 'the middle' }, empty: "None of it can be told against the plan.",
      rows: ROWS.map(([id, name, say]) => ({ id, name, flights: flights.map((f) => minutes(f[id], say)), middle: minutes(page[id].value, say) })),
    },
  };
}
