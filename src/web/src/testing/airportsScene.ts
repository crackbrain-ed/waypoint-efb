// The tab Airports and one airport as their scene of the gallery holds them.
import { airportsViews, infoOf, type AirportsCase } from './airportsViews.ts';
import { source } from './dom.ts';

const { airportOf, airportsOf, FEW, words } = await source('/src/stage/insights/airports.ts') as typeof import('../stage/insights/airports.ts');
const { skylineOf } = await source('/src/ui/lib/skyline.ts') as typeof import('../ui/lib/skyline.ts');
const log = await source('/src/stage/logbook.ts') as typeof import('../stage/logbook.ts');
const drawnOf = ({ view, code }: AirportsCase) => (code === undefined ? { tab: airportsOf(view, infoOf), begin: !view.flights } : { one: airportOf(view, code, infoOf), city: skylineOf(code) });
export const drawnAirports = () => ({ words, few: FEW, start: log.words.none, first: log.words.first, drawn: Object.fromEntries(Object.entries(airportsViews).map(([name, make]) => [name, drawnOf(make())])) });
