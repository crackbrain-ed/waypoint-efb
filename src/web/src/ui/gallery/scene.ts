import type { ComponentType } from 'react';

/** What a file in scenes/ gives. Only the default export is needed. */
export interface Scene {
  /** Draws the scene, or one view of it. Fixed, invented values only: no time of its own, no chance. */
  default: ComponentType<{ view?: string }>;
  /** The scene in several pictures, each by its name. */
  views?: string[];
  /** Window sizes beside the check sizes, as [1920, 1080]. */
  sizes?: [width: number, height: number][];
  /** Keys pressed in a view before its picture, as { focus: ['Tab'] }. */
  keys?: Record<string, string[]>;
  /** Measures the drawn scene at every size; gives a sentence for each thing that is wrong. */
  check?: (view?: string) => string[];
}

/** A scene named like a component shows that component in its states; any other name is a whole page. */
export const isPage = (name: string) => !/^[A-Z]\w*$/.test(name);
