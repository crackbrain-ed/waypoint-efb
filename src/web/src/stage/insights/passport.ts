// Your passport and your rhythm. The stamps, the weeks and the sentence are today's (insightsHome.ts); the days are the core's own, so the
// zone of this PC changes none of them. What was only imported gives no stamp, no airport and no flight here.
import { plural } from '../../insights.ts';
import { rhythm, stamps, weeks } from '../../insightsHome.ts';
import type { AirportStats, Insights } from '../../state.ts';

export const words = {
  passport: 'Your passport', airports: 'All airports', empty: 'Your first landing at an airport puts a stamp here.',
  rhythm: 'Your rhythm', evenings: 'Evenings',
};
export const chart = { label: 'Flights a week over the last 10 weeks', head: ['Week', 'Flights'] as [string, string], none: 'before your first flight' };

/** The country of an airport by its code. Null: nobody knows it, or the answer is not here yet. */
export type CountryOf = (code: string) => string | null;

/** The airports a recorded flight left from or landed at: the one set for every count of them. */
export const recorded = (view: Insights): AirportStats[] => view.airports.airports.filter((a) => a.visits > 0 || a.flights > 0);

/** "14 airports in 6 countries". The countries only when each airport has one: else the number would be too small. */
export function airportsSay(view: Insights, countryOf: CountryOf): string | null {
  const all = recorded(view);
  if (!all.length) return null;
  const countries = all.map((a) => countryOf(a.code)?.trim() || null), known = countries.every((c) => c !== null);
  return `${plural(all.length, 'airport')}${known ? ` in ${plural(new Set(countries).size, 'country', 'countries')}` : ''}`;
}

export function passportOf(view: Insights, countryOf: CountryOf) {
  const count = airportsSay(view, countryOf), shown = stamps(view).map(({ code, text }) => ({ code, text }));
  return { says: count && `${count}.${shown.length ? ' Newest stamp first.' : ''}`, stamps: shown };
}

const DAY = 86_400_000, WEEKDAYS = ['Sundays', 'Mondays', 'Tuesdays', 'Wednesdays', 'Thursdays', 'Fridays', 'Saturdays'];
const dayOf = (date: string) => Date.parse(`${date}T00:00:00Z`) / DAY;

/** The weekday that stands out: of five flights or more, one with at least two more than the next. Null: none does. */
export function usualDay(view: Insights): string | null {
  const flown = Array<number>(7).fill(0);
  for (const { date, flights } of view.you.calendar.days) flown[new Date(dayOf(date) * DAY).getUTCDay()] += flights;
  const [most, next] = [...flown].sort((a, b) => b - a);
  return flown.reduce((a, b) => a + b, 0) >= 5 && most - next >= 2 ? WEEKDAYS[flown.indexOf(most)] : null;
}

export interface Week { id: string; name: string; foot?: string; over?: string; value: number | null; figure: string }

/** Ten times seven days, the last one up to today. A week that was over before the first flight has no count: nothing was recorded yet. */
export function rhythmOf(view: Insights) {
  const { since } = view.you, first = since === null ? null : Math.floor((dayOf(view.today) - dayOf(since)) / 7), day = usualDay(view);
  const columns = weeks(view).map((n, i): Week => {
    const back = 9 - i, name = back === 0 ? 'This week' : back === 1 ? 'Last week' : `${back} weeks ago`, id = `w${back}`;
    const foot = back === 0 ? 'this week' : back === 9 ? name : undefined;
    if (n === 0 && (first === null || back > first)) return { id, name, foot, value: null, figure: 'Before your first flight' };
    return { id, name, foot, over: n ? `${n}` : undefined, value: n, figure: n ? plural(n, 'flight') : 'No flights' };
  });
  return { says: `${rhythm(view)}${day ? ` Mostly on ${day}.` : ''}`, columns, marked: { id: 'w0', text: 'this week' } };
}
