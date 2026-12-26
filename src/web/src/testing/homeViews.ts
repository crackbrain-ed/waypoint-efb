// What the top of Insights is drawn from in its tests, its scene and the check of the maps: the invented flights of the Logbook with a debrief.
import type { Debrief, Insights } from '../state.ts';
import { historyAt, logbookViews, twenty, type LogbookView } from './logbookViews.ts';
import { load, loadDebrief, loadInsights } from './snapshots.ts';

/** The days of the calendar as the core counts them: those of the flights in the logbook. */
export const daysOf = (days: string[]) => [...new Set(days)].sort().map((date) => ({ date, flights: days.filter((d) => d === date).length, imported: 0 }));
/** The newest flight with its recording. */
export function latest(change: (d: Debrief) => void = () => {}, more: Partial<Insights> = {}): Insights {
  const view = twenty({ imported: null, unreadable: 0, ...more }), d = loadDebrief('scored');
  d.id = view.logbook[0].id;
  change(d);
  view.you = { ...view.you, calendar: { ...view.you.calendar, days: daysOf(view.logbook.map((r) => r.date)) } };
  return { ...view, home: { ...view.home, latest: d, run: { now: 16, longest: 16 } } };
}
export function landed(word: 'firm' | 'hard', g: number, rate: number): Insights {
  const view = latest((d) => { d.notes = d.notes.filter((n) => n.kind === 'try'); Object.assign(d.landing!, { number: 52 }); Object.assign(d.landing!.parts[1], { points: 0 }); });
  Object.assign(view.logbook[0], { g, word, rate });
  view.home.run = { now: 0, longest: 16 };
  return view;
}
export function unscored(state: 'none' | 'partsOnly'): Insights {
  return latest((d) => {
    for (const score of [d.landing!, d.flight!]) Object.assign(score, { state, number: null });
    if (state === 'none') { d.landing!.parts.forEach((p) => { Object.assign(p, { points: null, reason: p.reason ?? 'touchdownUnseen' }); }); d.landing!.counted = 0; }
  });
}
export function withoutG(): Insights {
  const view = latest();
  Object.assign(view.logbook[0], { g: null, word: null, gReason: 'notRecorded', rate: 220 });
  return view;
}
const at = (insights: Insights): LogbookView => ({ told: load('vatsim-cruise'), insights, history: historyAt() });
export const homeViews = {
  last: () => at(latest()),
  hard: () => at(landed('hard', 1.92, 640)),
  unscored: () => at(unscored('none')),
  'without a G': () => at(withoutG()),
  gap: () => at(latest((d) => { d.profile.gaps = [{ from: '2026-01-10T10:21:00+00:00', to: '2026-01-10T10:26:00+00:00' }]; d.profile.points = d.profile.points.filter((p) => p.at < '2026-01-10T10:21' || p.at > '2026-01-10T10:26'); })),
  unread: () => at({ ...latest(), home: { ...latest().home, latest: null } }),
  first: () => at(loadInsights('none')),
  imported: () => logbookViews.imported(),
} satisfies Record<string, () => LogbookView>;
