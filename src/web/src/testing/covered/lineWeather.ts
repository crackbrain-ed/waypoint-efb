// The page of a flight in each light and each weather of an airport.
import { airportViews } from '../airportViews.ts';
import type { Scene } from '../coverage.ts';
import { lineScenes } from '../lineScenes.ts';

export default (): Promise<Scene[]> => lineScenes(Object.entries(airportViews).map(([name, make]) => [`the light or the weather: ${name}`, make()]));
