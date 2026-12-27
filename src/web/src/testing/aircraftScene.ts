// The tab Aircraft and the page of one type as their scene of the gallery holds them.
import { readFileSync } from 'node:fs';
import { aircraftViews, type AircraftView } from './aircraftViews.ts';
import { source } from './dom.ts';

const { aircraftOf, FEW, meaning, tables, typeOf, words } = await source('/src/stage/insights/aircraft.ts') as typeof import('../stage/insights/aircraft.ts');
const { measured } = await source('/src/stage/insights/measured.ts') as typeof import('../stage/insights/measured.ts');
const log = await source('/src/stage/logbook.ts') as typeof import('../stage/logbook.ts');
const { resolve } = await source('/src/wallpaperAircraft.ts') as typeof import('../wallpaperAircraft.ts');
const art = new URL('../../../../design-system/wallpapers/aircraft/', import.meta.url), types = JSON.parse(readFileSync(new URL('types.json', art), 'utf8'));
const fileOf = (type: string | null) => resolve(type, types).side.file;

const drawnView = ({ insights, code }: AircraftView) => ({ left: log.leftOut(insights), tab: code === undefined ? aircraftOf(insights) : null, one: code === undefined ? null : typeOf(insights, code) });
/** The drawings stand once, by their file. */
export function drawnAircraft() {
  const drawn = Object.fromEntries(Object.entries(aircraftViews).map(([name, view]) => [name, drawnView(view())])), names = Object.values(aircraftViews).flatMap((view) => view().insights.types.map((t) => t.name)), files = Object.fromEntries(names.map((n) => [n ?? '', fileOf(n)]));
  return { words, few: FEW, tables, meaning, measured, first: log.words.first, start: log.words.none, files, drawings: Object.fromEntries([...new Set(Object.values(files))].map((f) => [f, readFileSync(new URL(f, art), 'utf8')])), drawn };
}
