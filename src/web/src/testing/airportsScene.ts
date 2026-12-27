// The tab Airports and one airport as their scene of the gallery holds them.
import { airportsViews, infoOf, type AirportsCase } from './airportsViews.ts';
import { source } from './dom.ts';

const { airportOf, airportsOf, FEW, tables, words } = await source('/src/stage/insights/airports.ts') as typeof import('../stage/insights/airports.ts');
const { skylineOf } = await source('/src/ui/lib/skyline.ts') as typeof import('../ui/lib/skyline.ts');
const log = await source('/src/stage/logbook.ts') as typeof import('../stage/logbook.ts');
const tabOf = (view: AirportsCase['view']) => { const tab = airportsOf(view, infoOf); return tab && { ...tab, places: tab.places && { ...tab.places, rows: tab.places.rows.map((p) => ({ ...p, drawing: skylineOf(p.code).replace('sky-', '') })) } }; };
const drawnOf = ({ view, code }: AirportsCase) => (code === undefined ? { tab: tabOf(view), begin: !view.flights } : { one: airportOf(view, code, infoOf), city: skylineOf(code) });
export const drawnAirports = () => ({ words, few: FEW, tables, start: log.words.none, first: log.words.first, drawn: Object.fromEntries(Object.entries(airportsViews).map(([name, make]) => [name, drawnOf(make())])) });
