import type { ComponentType } from 'react';

/** What a file in scenes/ gives. Only the default export is needed. */
export interface Scene {
  /** Draws the scene, or one view of it. Fixed, invented values only: no time of its own, no chance. */
  default: ComponentType<{ view?: string }>;
  /** The scene in several pictures, each by its name. */
  views?: string[];
  /** Window sizes beside the check sizes, as [1920, 1080]. */
  sizes?: [width: number, height: number][];
  /** The sizes whose pictures are kept, for a scene with a sky, whose pictures are large and kept without its grain; every size is measured all the same. Without it, all are kept. By the name of a view it is for that view alone; one that is not named keeps all, one with an empty list none. */
  kept?: [width: number, height: number][] | Record<string, [width: number, height: number][]>;
  /** Keys pressed in a view before its picture, as { focus: ['Tab'] }. */
  keys?: Record<string, string[]>;
  /** The views that are only a sky: no colour may jump by more than one step, so that no band shows. */
  smooth?: string[];
  /** Still, the scene is the same but for the soft edges of a line that has just drawn itself: no still picture is kept, and more than those edges is a fault. */
  stillAlike?: boolean;
  /** What moves here has a scene of its own that keeps its still picture: the page is drawn and measured still, and none is kept. */
  stillElsewhere?: boolean;
  /** Measures the drawn scene at every size; gives a sentence for each thing that is wrong. */
  check?: (view?: string) => string[];
}

/** A scene named like a component shows that component in its states; any other name is a whole page. */
export const isPage = (name: string) => !/^[A-Z]\w*$/.test(name);
