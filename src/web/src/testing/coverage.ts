// The maps beside what is drawn. A component writes the id of its row on what it draws: data-v for a value, data-press for a press,
// data-act for the steps of an action. The page tasks give their scenes to `coverageWrong`; the rest of a map waits for its task (`until`).
import type { ActivityRow } from '../wire/activities.ts';
import type { PressRow, ValueRow } from '../wire/rows.ts';

export interface Maps { values: Record<string, ValueRow>; presses: Record<string, PressRow<never>>; activities: Record<string, ActivityRow> }
export interface Scene { name: string; place: 'pc' | 'device'; markup: string }

const marks = { values: 'data-v', presses: 'data-press', activities: 'data-act' } as const;
const drawnIn = (markup: string, mark: string) => [...markup.matchAll(new RegExp(`\\b${mark}="([^"]*)"`, 'g'))].map((m) => m[1]);

/** The line is one drawing and writes no ids, and neither does the sentence: what is found in them stands for their rows. */
const onTheLine: Record<string, RegExp> = {
  'say.text': /class="wl-sentence"/, 'say.since': /class="wl-sentence__time"/,
  // The countdown is the sentence, with the press that stops it.
  'trk.count': /class="wl-sentence"[^]*data-press="deb\.leave"/,
  // An unclear answer of the airline's site comes after Dispatch, as the sentence of its step.
  'pre.case.unsure': /class="wl-sentence"[^]*Can't tell if the booking was made/,
  // The row of its own is the same drawing: the frame gives it one in a narrow window.
  'atc.row': /wl-app-shell__side--atc/, 'atc.line': /wl-line__path--(ahead|none)"/, 'atc.mark': /class="wl-sector-mark"/,
  'out.charts.show': /data-press="out\.charts"/, 'out.ofp.show': /data-press="out\.ofp"/, 'out.radar.show': /data-press="net\.track"/,
  'line.position': /class="wl-aircraft"[^>]* transform="translate\(\d/, 'line.pitch': /class="wl-aircraft"[^>]* rotate\(/, 'line.aircraft': /<g class="wl-aircraft"[^>]*><path d="M/,
  'air.windahead': /class="wl-wind-arrow[^>]* data-plan="true"/, 'air.descent': /the planned descent\./i, 'air.wrongalt': /class="wl-sentence"[^]*(Set standard|Set QNH [\d.]+)\. You are/,
  'line.profile': /class="wl-line__path [^>]* d="M/, 'line.times': /class="wl-line-node__time"[^>]*>\d\d:\d\dZ/, 'line.start': /class="wl-line__start"/, 'air.turb': /class="wl-stretch" data-kind="turbulence"/, 'air.storms': /class="wl-stretch" data-kind="storms"/,
  // A step of a time away is its sentence with its own presses.
  'away.step': /class="wl-sentence"[^]*data-press="away\.(now|back|connect|cancel|end)"/, 'away.taken': /class="wl-sentence"[^]*data-press="away\.back"/, 'away.stretch': /class="wl-line__path wl-line__path--away"/,
  // What is behind every page.
  wall: /class="wl-sky-ground__picture"/,
  // The light, and the weather behind the words of an airport: what is drawn there is the row.
  // The page of a flight, or of before and after one, has a stage; every other page has none.
  'sky.other': /class="wl-sky-ground" style=[^]*<main class="wl-app-shell__page"/,
  'sky.page': /class="wl-sky-ground" style=/, 'wx.light.dep': /class="wl-sky-ground" style=/, 'wx.light.arr': /class="wl-sky-ground" style=/, 'line.light': /class="wl-sun-mark"/, 'sky.mark': /class="wl-sun-mark"/,
  'wx.name': /class="wl-weather-block__name"/, 'wx.metar': /class="wl-weather-block__metar"/, 'wx.differs': /class="wl-weather-block__differs"/, 'wx.wind': /class="wl-weather-block__sign"><svg class="wl-wind-arrow"/, 'wx.clear': /wl-weather-block__name">[A-Z]{4}<\/span>, clear</,
  'wx.cloud': /class="wl-conditions__cloud"/, 'wx.rain': /class="wl-conditions__rain"/, 'wx.snow': /class="wl-conditions__snow"/, 'wx.fog': /class="wl-conditions__fog"/, 'wx.storm': /class="wl-conditions__storm"/, 'wx.city': /href="#sky-/,
};
/** What any press of an open page does beside its own work, or the page once by itself: what shows it stands for it. */
const anywhere: Record<string, RegExp> = { 'fly.sessions': /data-act="act\.sessions"/, 'lock.input': /class="wl-app-shell"/ };
/** A control whose press is on its way shows it itself. */
const onThePress = /data-press="[^"]+"[^>]* aria-busy="true"/;
/** The ids of the values in a drawing. */
const valuesIn = (markup: string) => [...drawnIn(markup, marks.values), ...Object.keys(onTheLine).filter((id) => onTheLine[id].test(markup))];

/** A row nobody draws, one that is drawn and still waits, a drawing without a row, and a press on a device that is for the PC. */
export function coverageWrong(maps: Maps, scenes: Scene[]): string[] {
  const found: string[] = [];
  for (const map of Object.keys(marks) as (keyof Maps)[]) {
    const rows = maps[map] as Record<string, { until?: string }>, drawn = new Set(scenes.flatMap((s) => (map === 'values' ? valuesIn(s.markup) : [...drawnIn(s.markup, marks[map]), ...(map === 'presses' ? Object.keys(anywhere).filter((id) => anywhere[id].test(s.markup)) : []), ...(map === 'activities' && onThePress.test(s.markup) ? ['act.press'] : [])])).filter((id) => !(id in onTheLine) || Object.hasOwn(rows, id)));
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
