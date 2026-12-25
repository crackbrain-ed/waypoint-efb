// The words of the Insights pages. A value that can't be told says so; nothing is compared with anyone else.
import type { CaughtItem, Figure, GoalChoice, Insights, InsightMilestone, MuteTopic, Piece, StableShare } from './state.ts';
import { formatNumber, shortDate } from './viewModel.ts';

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

/** The landings of a chart in words. */
export function ratesText(points: { rate: number }[]): string {
  const rates = points.map((p) => Math.round(p.rate));
  return `from ${formatNumber(Math.min(...rates))} to ${formatNumber(Math.max(...rates))} ft/min. The latest: ${formatNumber(rates.at(-1)!)} ft/min.`;
}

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
  return 'Pushback within 45 min of Start';
}

export interface MilestoneText { icon: string; name: string; when: string }

export function milestoneText(m: InsightMilestone, today: string): MilestoneText {
  const day = dayName(m.date, today);
  const at = (...more: (string | null | undefined | false)[]) => [day, ...more.filter(Boolean)].join(', ');
  const through = `Through ${lower(day)}`;
  switch (m.kind) {
    case 'firstFlight': return { icon: 'logbook', name: 'First flight in your logbook', when: at(routeText(m.from, m.to)) };
    case 'firstLanding': return { icon: 'landing', name: `First landing at ${m.code}`, when: at(m.value !== null && `${formatNumber(Math.round(m.value))} ft/min`) };
    case 'firstType': return { icon: 'plane', name: `First flight on the ${m.type}`, when: at(m.code) };
    case 'bandStreak': return { icon: 'star', name: `${m.count} soft or good in a row`, when: through };
    case 'stableStreak': return { icon: 'star', name: `${m.count} stable approaches in a row`, when: through };
    case 'flights': return { icon: 'logbook', name: `${m.count} flights`, when: day };
    case 'hours': return { icon: 'timer', name: `${m.count} hours in your logbook`, when: day };
    default: return { icon: 'star', name: `Best landing score so far: ${m.value}`, when: at(m.code && `into ${m.code}`) };
  }
}

/** What a run of landings counts, for "How measured". */
export const RUN_RULE = 'A run counts soft and good landings alike, by the G at touchdown. A landing without a G reading is passed over: it adds nothing and ends nothing. '
  + "A flight that can't be read, or whose landing was not recorded at all, ends a run. "
  + 'Every flight in the logbook is counted this way, so a run and its milestone can have changed once, and one already reached can be gone where its landings have no G.';

const CAUGHT: Record<string, string> = {
  tonights: "The plan was not tonight's", filing: 'The filing differed from the plan', atOrigin: 'The aircraft was not at the departure airport',
  aircraft: 'The aircraft differed from the plan', callsign: 'The callsign differed', planRead: 'A newer plan was read',
};

export const caughtText = (item: CaughtItem) => ({
  title: CAUGHT[item.what] ?? 'A check found a difference',
  detail: item.note ?? '',
  badge: item.what === 'planRead' ? 'Read again' : item.stillSo ? 'Still so at pushback' : 'Fixed',
});

export const MUTE_LABELS: Record<MuteTopic, string> = { slowEarlier: 'Approach speed notes', descentLate: 'Descent timing notes' };

/** The pieces by their kind alone: two steps of wayPoint's own side by side are one piece here. */
export const byKind = (pieces: Piece[]) => pieces.reduce<Pick<Piece, 'kind' | 'from' | 'to'>[]>((all, { kind, from, to }) => {
  const last = all.at(-1);
  return last?.kind === kind ? [...all.slice(0, -1), { ...last, to }] : [...all, { kind, from, to }];
}, []);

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
