// The page of a flight with each foot of the line and each word of ATC.
import type { Scene } from '../coverage.ts';
import { lineScenes } from '../lineScenes.ts';
import { stageViews } from '../stageViews.ts';

export default (): Promise<Scene[]> => lineScenes([
  ...Object.entries(stageViews.foot).map(([name, view]): [string, unknown] => [`the foot: ${name}`, view()[0]]),
  ...Object.entries(stageViews.atc).map(([name, view]): [string, unknown] => [`ATC: ${name}`, view()[0]]),
]);
