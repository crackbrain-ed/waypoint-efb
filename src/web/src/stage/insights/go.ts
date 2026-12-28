// The third part of Insights: what the pilot's flights say before the next one, or where to fly while none is planned. One of the two, never both.
// Every sentence is the core's (BeforeYouGo.cs, FlyNext.cs); here stand the name of its line and the day before it.
import { dayText as dayOf } from '../../insights.ts';
import type { BeforeYouGo, FlyNext, GoalView, Insights } from '../../state.ts';
import { goalName } from './focus.ts';
import { wayTo, type Way } from './ways.ts';

export const words = {
  next: 'Fly next', plan: 'Plan it', none: 'Your flights have no other airport that wayPoint knows.', reading: 'Your flights are still being read.',
  names: { been: 'The airport', last: 'Last time', runways: 'Runway', taxiIn: 'Taxi in', stable: 'At 1,000 ft', airTime: 'Air time', goal: 'Your goal' } as Record<string, string>,
};
const planName = (from: string, to: string) => `Plan ${from} to ${to}`, title = (from: string | null, to: string) => `Before you go: ${from ? `${from} to ${to}` : to}`;

export interface GoLine { id: string; name: string; says: string; ways?: Way[]; more?: string }
export interface Idea { from: string; to: string; route: string; why: string; when: string; press: string }
export type Go =
  | { kind: 'before'; title: string; sub: string; ways: Way[]; lines: GoLine[]; note: string | null }
  | { kind: 'next'; title: string; sub: string; ideas: Idea[]; none: string | null };

/** A day stays in one piece where the line is narrow. */
const dayText = (date: string, today: string) => dayOf(date, today).replaceAll(' ', '\u00a0');
const capital = /^[A-Z]/;
/** "3 Dec, runway 24L": a sentence of its own begins anew. */
const dated = (on: string | null, says: string, today: string) => (on ? `${dayText(on, today)}${capital.test(says) ? '.' : ','} ${says}` : says);

/** The numbers of the core's sentences that open their flights, by the line they stand in. */
function waysOf({ been, stable, runways, sets }: BeforeYouGo): Record<string, Way[]> {
  const held = 'Stable at 1,000 ft on ';
  return {
    been: [...wayTo(sets, 'been.landings', been.landings), ...(been.landings ? [] : wayTo(sets, 'been.starts', been.starts, 'with wayPoint. '))],
    stable: stable ? [...wayTo(sets, 'stable.stable', stable.stable, held), ...wayTo(sets, 'stable.judged', stable.judged, `${held}${stable.stable} of `)] : [],
    runways: (runways?.runways ?? []).flatMap((r) => wayTo(r.sets, 'landings', r.landings, `${r.runway} on `)),
  };
}

function beforeOf(view: BeforeYouGo, goals: readonly GoalView[], today: string, nameOf: (code: string) => string | null): Go {
  const { from, to, been, lines } = view, ways = waysOf(view), landed = been.landings > 0, there = lines.find((l) => l.id === 'been')?.words ?? '';
  return {
    kind: 'before', title: title(from, to), sub: landed ? there : nameOf(to) ?? to, ways: landed ? ways.been : [], note: lines.find((l) => l.id === 'waiting')?.words ?? null,
    lines: lines.filter(({ id }) => id !== 'waiting' && !(landed && id === 'been')).map(({ id, on, words: says }) => {
      const [what, which] = id.split(':'), goal = goals.find((g) => g.id === which);
      return goal ? { id, name: words.names.goal, says: `${goalName(goal)}.`, more: says } : { id, name: words.names[what] ?? '', says: dated(on, says, today), ways: ways[id] };
    }),
  };
}

function nextOf({ stand, offers, toCome }: FlyNext, today: string): Go {
  return {
    kind: 'next', title: words.next, sub: stand.words, none: offers.length || !stand.code ? null : toCome ? words.reading : words.none,
    ideas: offers.map(({ kind, from, to, on, routeOn, words: why }) => ({
      from, to, route: `${from} to ${to}`, why, when: `${kind === 'way' ? 'On' : 'Last on'} ${dayText(on, today)}${routeOn ? `, on this route on ${dayText(routeOn, today)}` : ''}.`, press: planName(from, to),
    })),
  };
}

/** Null: the core has neither. */
export function goOf({ before, flyNext, coaching, today }: Insights, nameOf: (code: string) => string | null): Go | null {
  return before ? beforeOf(before, coaching.goals, today, nameOf) : flyNext ? nextOf(flyNext, today) : null;
}
