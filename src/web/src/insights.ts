// The words of the Insights pages. A value that can't be told says so; nothing is compared with anyone else.
import type { CaughtItem, Figure, GoalChoice, Insights, InsightMilestone, MuteTopic, StableShare } from './state.ts';
import { formatNumber, shortDate } from './wire/format.ts';

const dayBefore = (date: string) => new Date(Date.parse(`${date}T00:00:00Z`) - 86_400_000).toISOString().slice(0, 10);

/** "14 Dec", with the year when it is not this one. */
export const dayText = (date: string, today: string) =>
  `${shortDate(`${date}T00:00:00Z`)}${date.slice(0, 4) === today.slice(0, 4) ? '' : ` ${date.slice(0, 4)}`}`;

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
/** The month alone, for an axis: of "2026-01" or "2026-01-09". */
export const monthWord = (date: string) => MONTHS[Number(date.slice(5, 7)) - 1];

/** "Tonight" and "Last night" only for the flight's own day. */
export const dayName = (date: string, today: string) =>
  date === today ? 'Tonight' : date === dayBefore(today) ? 'Last night' : dayText(date, today);

const lower = (text: string) => (text === 'Tonight' || text === 'Last night' ? text.toLowerCase() : text);

export const plural = (n: number, one: string, many = `${one}s`) => `${formatNumber(n)} ${n === 1 ? one : many}`;

export function blockText(minutes: number): string {
  const total = Math.round(minutes);
  const [h, m] = [Math.floor(total / 60), total % 60];
  return h ? `${h} h ${String(m).padStart(2, '0')} min` : `${m} min`;
}

export const hoursText = (minutes: number) => formatNumber(Math.round(minutes / 60));
export const numberText = (value: number) => formatNumber(Math.round(value));
export const routeText = (from: string | null, to: string | null) => (from && to ? `${from} to ${to}` : from ?? to);

/** What a median or a total leaves out, to stand beside it; empty when it leaves nothing out. */
export const untold = ({ counted, of }: Pick<Figure, 'counted' | 'of'>) =>
  (counted < of ? `${formatNumber(of - counted)} without a value` : '');

export function shareText(share: StableShare): string {
  if (!share.judged) return share.cantTell ? 'Not judged' : 'Not enough flights yet';
  return `${share.stable} of ${share.judged}${share.cantTell ? `, ${share.cantTell} not judged` : ''}`;
}

export function againstPlan(minutes: number | null): string {
  if (minutes === null) return 'no plan to compare';
  const whole = Math.round(minutes);
  return whole === 0 ? 'as planned' : `${Math.abs(whole)} min ${whole > 0 ? 'over' : 'under'} plan`;
}

/** What the last ten say beside the first ten; null until both are told. */
export function rateTrend(last: number | null, first: number | null): string | null {
  if (last === null || first === null) return null;
  const word = Math.abs(last - first) < 10 ? 'stayed about the same' : last < first ? 'came down' : 'rose';
  return `it was ${formatNumber(Math.round(first))} over your first 10, so it ${word}`;
}

export function goalName(goal: GoalChoice): string {
  if (goal.id === 'stable') return 'Stable by 1,000 ft';
  if (goal.id === 'touchdown') return 'Soft or good touchdown';
  if (goal.id === 'rate') return `Landing rate ${goal.from} to ${goal.to} ft/min`;
  if (goal.id === 'descent') return 'Top of descent within 2 min of plan';
  if (goal.id === 'threshold') return 'Touchdown up to 2,500 ft past the threshold';
  if (goal.id === 'centreline') return 'Touchdown within 20 ft of the centreline';
  return 'Off blocks within 45 min of Dispatch';
}

export interface MilestoneText { icon: string; name: string; when: string }

/** "First landings with wayPoint at XEXA, XEXB and 2 more". Where the pilot flew before wayPoint nobody can tell for sure, so it never claims more. */
export function firstLandings(places: readonly string[], most = places.length): string {
  const shown = places.slice(0, most), more = places.length - shown.length;
  return `${places.length === 1 ? 'First landing' : 'First landings'} with wayPoint at ${more ? `${shown.join(', ')} and ${more} more` : shown.join(', ').replace(/, ([^,]*)$/, ' and $1')}`;
}
export function milestoneText(m: InsightMilestone, today: string): MilestoneText {
  const day = dayName(m.date, today);
  const at = (...more: (string | null | undefined | false)[]) => [day, ...more.filter(Boolean)].join(', ');
  const through = `Through ${lower(day)}`;
  switch (m.kind) {
    case 'firstFlight': return { icon: 'logbook', name: 'First flight in your logbook', when: at(routeText(m.from, m.to)) };
    case 'firstLanding': return { icon: 'landing', name: firstLandings([m.code!]), when: at(m.value !== null && `${formatNumber(Math.round(m.value))} ft/min`) };
    case 'firstType': return { icon: 'plane', name: `First flight on the ${m.type} with wayPoint`, when: at(m.code) };
    case 'bandStreak': return { icon: 'star', name: `${m.count} soft or good in a row`, when: through };
    case 'stableStreak': return { icon: 'star', name: `${m.count} stable approaches in a row`, when: through };
    case 'flights': return { icon: 'logbook', name: `${m.count} flights`, when: day };
    case 'hours': return { icon: 'timer', name: `${m.count} hours in your logbook`, when: day };
    default: return { icon: 'star', name: `Best landing score so far: ${m.value}`, when: at(m.code && `into ${m.code}`) };
  }
}

/** What a run of landings counts, for "How measured". */
export const RUN_RULE = 'A run counts soft and good landings alike, by the G at touchdown. A landing without a G reading can\'t be judged, whatever its rate, and ends a run. '
  + "So does a flight that can't be read. "
  + 'Every flight in the logbook is counted this way, so a run and its milestone can have changed once, and one already reached can be gone where its landings have no G.';

const CAUGHT: Record<string, string> = {
  tonights: "The plan was not tonight's", filing: 'The filed plan differed from yours', atOrigin: 'The aircraft was not at the departure airport',
  aircraft: 'The aircraft differed from the plan', callsign: 'The callsign differed', planRead: 'A newer plan was read',
};

export const caughtText = (item: CaughtItem) => ({
  title: CAUGHT[item.what] ?? 'A check found a difference',
  detail: item.note ?? '',
  badge: item.what === 'planRead' ? 'Read again' : item.stillSo ? 'Still so at off blocks' : 'Fixed',
});

export const MUTE_LABELS: Record<MuteTopic, string> = { slowEarlier: 'Approach speed notes', descentLate: 'Descent timing notes' };

export const PIECE_WORDS = { waypoint: 'A wayPoint step', tool: 'Waiting for a tool', pilot: 'Your own time', unknown: 'Not told apart' } as const;

export const SOURCE = "wayPoint's own logbook: its recordings of your flights in the sim";
export const FOOTER = "Only ever your own flights. Never compared with other pilots or with the airline's points.";

/** How a number was worked out, with the day the logbook reaches and the method's version. */
export function measure(view: Insights, method: string, options: { age?: string; footer?: boolean; imported?: boolean } = {}) {
  const through = view.through ? `Through ${dayText(view.through, view.today)}`
    : view.imported ? `Imported ${dayText(view.imported.broughtInAt.slice(0, 10), view.today)}` : 'No flights yet';
  const left = view.unreadable ? ` ${plural(view.unreadable, 'flight')} can't be read and ${view.unreadable === 1 ? 'is' : 'are'} left out.` : '';
  return {
    source: options.imported && view.imported ? `${SOURCE}, and VATSIM's public history, imported` : SOURCE, age: options.age ? `${options.age}, ${lower(through)}` : through,
    method: `${method}${left} Method ${view.method}, scores ${view.scoreMethod}.`, stale: false, footer: options.footer ? FOOTER : undefined,
  };
}
