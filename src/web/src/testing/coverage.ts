// The maps beside what is drawn. A component writes the id of its row on what it draws: data-v for a value, data-press for a press,
// data-act for the steps of an action. The parts in wire/drawn/ draw the scenes; a row that nothing draws yet names its task (`until`).
import type { ActivityRow } from '../wire/activities.ts';
import type { PressRow, ValueRow } from '../wire/rows.ts';
import { drawnIn, drawnOf, marks, onTheLine, type Drawn } from './drawn.ts';

export interface Maps { values: Record<string, ValueRow>; presses: Record<string, PressRow<never>>; activities: Record<string, ActivityRow> }
export interface Scene { name: string; place: 'pc' | 'device'; markup: string }

/** The rows of a map with the ids drawn for it. What the line draws counts only where a row has its id. */
const both = (maps: Maps, drawn: Drawn, map: keyof Maps) => {
  const rows = maps[map] as Record<string, { until?: string }>;
  return { rows, ids: drawn[map].filter((id) => !(id in onTheLine) || Object.hasOwn(rows, id)) };
};
const noRow = (maps: Maps, drawn: Drawn, map: keyof Maps) => {
  const { rows, ids } = both(maps, drawn, map);
  return ids.filter((id) => !Object.hasOwn(rows, id)).map((id) => `${id}: drawn as ${marks[map]}, and the map has no such row`);
};
const each = Object.keys(marks) as (keyof Maps)[];
/** A drawing without a row. */
export const rowless = (maps: Maps, drawn: Drawn): string[] => each.flatMap((map) => noRow(maps, drawn, map));

/** A row nobody draws, one that is drawn and still waits, and a drawing without a row. */
export const rowsWrong = (maps: Maps, drawn: Drawn): string[] => each.flatMap((map) => {
  const { rows, ids } = both(maps, drawn, map), there = new Set(ids);
  return [...Object.entries(rows).flatMap(([id, row]) => [
    ...(!there.has(id) && !row.until ? [`${id}: no scene draws it, and no task is named that will`] : []),
    ...(there.has(id) && row.until ? [`${id}: it is drawn: take until: '${row.until}' off`] : []),
  ]), ...noRow(maps, drawn, map)];
});

/** A press on a device that is for the PC. */
export const deviceWrong = (maps: Maps, scenes: Scene[]): string[] => scenes.filter((s) => s.place === 'device')
  .flatMap(({ name, markup }) => drawnIn(markup, marks.presses).filter((id) => maps.presses[id]?.who === 'pc').map((id) => `${id}: for the PC only, and drawn on a device in ${name}`));

export const coverageWrong = (maps: Maps, scenes: Scene[]): string[] => [...rowsWrong(maps, drawnOf(scenes, new Set())), ...deviceWrong(maps, scenes)];

/** An action wayPoint works on without a row that shows how far it is. */
export const activityWrong = ({ presses, activities }: Maps): string[] =>
  Object.entries(presses).flatMap(([id, r]) => (r.works && !Object.hasOwn(activities, r.works) ? [`${id}: wayPoint works on it, and ${r.works} is no row of the activities`] : []));

/** What waits, by its task. */
export function waiting(maps: Maps): Record<string, number> {
  const by: Record<string, number> = {};
  for (const { until } of Object.values(maps).flatMap((rows) => Object.values(rows as Record<string, { until?: string }>))) if (until) by[until] = (by[until] ?? 0) + 1;
  return Object.fromEntries(Object.entries(by).sort(([a], [b]) => a.localeCompare(b, 'en', { numeric: true })));
}

/** What a pilot of 1.0.14 had in the Logbook: each value and press with the tabs it stands on now, and the ids of today where it has others. A dialog has no tab. */
export interface Kept { was: string; what: string; on: string[] | null; now?: string[]; /** Why it is not there any more. */ gone?: string }
export const lostOf = (kept: Kept[], tabs: Drawn['tabs']): string[] => {
  const places = Object.entries(tabs).map(([tab, ids]) => ({ tab, ids: new Set(ids) }));
  return kept.flatMap(({ was, what, on, now = [was], gone }) => {
    if (gone) return places.some((p) => p.ids.has(was)) ? [`${was} (${what}): is drawn, and listed as gone`] : [];
    const there = (id: string, tab?: string) => places.some((p) => p.ids.has(id) && (!on || (tab ? p.tab === tab : on.includes(p.tab))));
    return [...now.filter((id) => !there(id)).map((id) => `${was} (${what}): ${id} is not drawn`), ...(on ?? []).filter((tab) => !now.some((id) => there(id, tab))).map((tab) => `${was} (${what}): not on ${tab}`)];
  });
};
