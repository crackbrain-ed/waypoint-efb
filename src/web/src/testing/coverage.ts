// The maps beside what is drawn. A component writes the id of its row on what it draws: data-v for a value, data-press for a press,
// data-act for the steps of an action. The page tasks give their scenes to `coverageWrong`; the rest of a map waits for its task (`until`).
import type { ActivityRow } from '../wire/activities.ts';
import type { PressRow, ValueRow } from '../wire/rows.ts';

export interface Maps { values: Record<string, ValueRow>; presses: Record<string, PressRow<never>>; activities: Record<string, ActivityRow> }
export interface Scene { name: string; place: 'pc' | 'device'; markup: string }

const marks = { values: 'data-v', presses: 'data-press', activities: 'data-act' } as const;
const drawnIn = (markup: string, mark: string) => [...markup.matchAll(new RegExp(`\\b${mark}="([^"]*)"`, 'g'))].map((m) => m[1]);

/** A row nobody draws, one that is drawn and still waits, a drawing without a row, and a press on a device that is for the PC. */
export function coverageWrong(maps: Maps, scenes: Scene[]): string[] {
  const found: string[] = [];
  for (const map of Object.keys(marks) as (keyof Maps)[]) {
    const rows = maps[map] as Record<string, { until?: string }>, drawn = new Set(scenes.flatMap((s) => drawnIn(s.markup, marks[map])));
    for (const [id, row] of Object.entries(rows)) {
      if (!drawn.has(id) && !row.until) found.push(`${id}: no scene draws it, and no task is named that will`);
      if (drawn.has(id) && row.until) found.push(`${id}: it is drawn: take until: '${row.until}' off`);
    }
    for (const id of drawn) if (!Object.hasOwn(rows, id)) found.push(`${id}: drawn as ${marks[map]}, and the map has no such row`);
  }
  for (const { name, place, markup } of scenes) {
    if (place === 'device') for (const id of drawnIn(markup, marks.presses)) if (maps.presses[id]?.who === 'pc') found.push(`${id}: for the PC only, and drawn on a device in ${name}`);
  }
  return found;
}

/** An action wayPoint works on without a row that shows how far it is. */
export const activityWrong = ({ presses, activities }: Maps): string[] =>
  Object.entries(presses).flatMap(([id, r]) => (r.works && !Object.hasOwn(activities, r.works) ? [`${id}: wayPoint works on it, and ${r.works} is no row of the activities`] : []));

/** What waits, by its task. */
export function waiting(maps: Maps): Record<string, number> {
  const by: Record<string, number> = {};
  for (const { until } of Object.values(maps).flatMap((rows) => Object.values(rows as Record<string, { until?: string }>))) if (until) by[until] = (by[until] ?? 0) + 1;
  return Object.fromEntries(Object.entries(by).sort(([a], [b]) => a.localeCompare(b, 'en', { numeric: true })));
}
