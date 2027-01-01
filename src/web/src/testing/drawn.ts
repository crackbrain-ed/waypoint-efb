// What scenes draw, as ids alone, and the kept lists of the parts that draw every view (wire/drawn/).
import { readdirSync, readFileSync } from 'node:fs';
import type { Maps, Scene } from './coverage.ts';

/** What some scenes draw. `tabs`: by the open tab, '' without one, which ids of `named` stand there. `book`: the scenes with a tab. */
export interface Drawn { values: string[]; presses: string[]; activities: string[]; tabs: Record<string, string[]>; scenes: { pc: number; device: number; book: number } }

export const marks = { values: 'data-v', presses: 'data-press', activities: 'data-act' } as const;
export const drawnIn = (markup: string, mark: string) => [...markup.matchAll(new RegExp(`\\b${mark}="([^"]*)"`, 'g'))].map((m) => m[1]);

/** The line is one drawing and writes no ids, and neither does the sentence: what is found in them stands for their rows. */
export const onTheLine: Record<string, RegExp> = {
  'say.text': /class="wl-sentence"/, 'say.since': /class="wl-sentence__time"/,
  // The countdown is the sentence, with the press that stops it.
  'trk.count': /class="wl-sentence"[^]*data-press="deb\.leave"/,
  // An unclear answer of the airline's site comes after Dispatch, as the sentence of its step.
  'pre.case.unsure': /class="wl-sentence"[^]*may already be booked/,
  // The row of its own is the same drawing: the frame gives it one in a narrow window.
  'atc.row': /wl-app-shell__side--atc/, 'atc.line': /wl-line__path--(ahead|none)"/, 'atc.mark': /class="wl-sector-mark"/,
  'out.charts.show': /data-press="out\.charts"/, 'out.ofp.show': /data-press="out\.ofp"/, 'out.radar.show': /data-press="net\.track"/,
  'line.position': /class="wl-aircraft"[^>]* transform="translate\(\d/, 'line.pitch': /class="wl-aircraft"[^>]* rotate\(/, 'line.aircraft': /<g class="wl-aircraft"[^>]*><path d="M/,
  'air.windahead': /class="wl-wind-arrow[^>]* data-plan="true"/, 'air.descent': /the planned descent\./i,
  'line.places': />(?:Parking|Stand|Taxiway|Runway) \w+</,
  'line.profile': /class="wl-line__path [^>]* d="M/, 'line.times': /class="wl-line-node__time"[^>]*>\d\d:\d\dZ/, 'line.start': /class="wl-line__start"/, 'air.turb': /class="wl-stretch" data-kind="turbulence"/, 'air.storms': /class="wl-stretch" data-kind="storms"/,
  // A callsign that is taken is its sentence with its own press.
  'away.taken': /class="wl-sentence"[^]*data-press="away\.back"/, 'away.stretch': /class="wl-line__path wl-line__path--away"/,
  // What is behind every page.
  wall: /class="wl-sky-ground__picture"/,
  // The light, and the weather behind the words of an airport: what is drawn there is the row.
  // The page of a flight, or of before and after one, has a stage; every other page has none.
  'sky.other': /class="wl-sky-ground" style=[^]*<main class="wl-app-shell__page"/,
  'sky.page': /class="wl-sky-ground" style=/, 'wx.light.dep': /class="wl-sky-ground" style=/, 'wx.light.arr': /class="wl-sky-ground" style=/, 'line.light': /class="wl-sun-mark"/,
  'wx.name': /class="wl-weather-block__name"/, 'wx.metar': /class="wl-weather-block__metar"/, 'wx.differs': /class="wl-weather-block__differs"/, 'wx.wind': /class="wl-weather-block__sign"><svg class="wl-wind-arrow"/, 'wx.clear': /wl-weather-block__now"><b>clear</,
  'wx.cloud': /class="wl-conditions__cloud"/, 'wx.rain': /class="wl-conditions__rain"/, 'wx.snow': /class="wl-conditions__snow"/, 'wx.fog': /class="wl-conditions__fog"/, 'wx.storm': /class="wl-conditions__storm"/, 'wx.city': /href="#sky-/,
};
/** What any press of an open page does beside its own work, or the page once by itself: what shows it stands for it. */
const anywhere: Record<string, RegExp> = { 'fly.sessions': /data-act="act\.sessions"/, 'lock.input': /class="wl-app-shell"/, 'found.back': /data-v="pre\.case\.found"/, 'dis.back': /wayPoint looks for your booking/ };
/** A control whose press is on its way shows it itself. */
const onThePress = /data-press="[^"]+"[^>]* aria-busy="true"/;
/** The ids of the values in a drawing. */
const valuesIn = (markup: string) => [...drawnIn(markup, marks.values), ...Object.keys(onTheLine).filter((id) => onTheLine[id].test(markup))];

export const tabOf = (markup: string) => /role="tab"[^>]*aria-selected="true"[^>]*>(?:<[^>]*>)*([^<]*)/.exec(markup)?.[1] ?? null;

const once = (ids: string[]) => [...new Set(ids)].sort();
const byTab = (all: [string, string[]][]) => Object.fromEntries(once(all.map(([tab]) => tab)).map((tab) => [tab, once(all.flatMap(([at, ids]) => (at === tab ? ids : [])))]));

export function drawnOf(scenes: Scene[], named: Set<string>): Drawn {
  const count = (is: (s: Scene) => boolean) => scenes.filter(is).length;
  return {
    values: once(scenes.flatMap((s) => valuesIn(s.markup))),
    presses: once(scenes.flatMap((s) => [...drawnIn(s.markup, marks.presses), ...Object.keys(anywhere).filter((id) => anywhere[id].test(s.markup))])),
    activities: once(scenes.flatMap((s) => [...drawnIn(s.markup, marks.activities), ...(onThePress.test(s.markup) ? ['act.press'] : [])])),
    tabs: byTab(scenes.map((s) => [tabOf(s.markup) ?? '', [...drawnIn(s.markup, marks.values), ...drawnIn(s.markup, marks.presses)].filter((id) => named.has(id))])),
    scenes: { pc: count((s) => s.place === 'pc'), device: count((s) => s.place === 'device'), book: count((s) => tabOf(s.markup) !== null) },
  };
}

const root = new URL('../../../../tests/fixtures/', import.meta.url);
/** The ids whose tab is kept: what a pilot of 1.0.14 had, and where it has other ids now. */
export const insightIds = () => new Set((JSON.parse(readFileSync(new URL('pin/insights-1.0.14.json', root), 'utf8')) as { was: string; now?: string[] }[]).flatMap((k) => [k.was, ...(k.now ?? [])]));

export const listOf = (part: string) => new URL(`drawn/${part}.json`, root);
/** The list of each part, by its name. */
export const keptLists = (): Record<string, Drawn> => Object.fromEntries(readdirSync(new URL('drawn/', root)).sort().map((f) => [f.replace(/\.json$/, ''), JSON.parse(readFileSync(new URL(`drawn/${f}`, root), 'utf8')) as Drawn]));

export function together(lists: Record<string, Drawn>): Drawn {
  const all = Object.values(lists), sum = (of: keyof Drawn['scenes']) => all.reduce((n, d) => n + d.scenes[of], 0);
  return {
    values: once(all.flatMap((d) => d.values)), presses: once(all.flatMap((d) => d.presses)), activities: once(all.flatMap((d) => d.activities)),
    tabs: byTab(all.flatMap((d) => Object.entries(d.tabs))), scenes: { pc: sum('pc'), device: sum('device'), book: sum('book') },
  };
}
