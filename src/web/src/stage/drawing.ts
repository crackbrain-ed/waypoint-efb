// What every stage gives the page, put together the same way: a stage names its sentence, its values, its list and the shape of its line.
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import { stepAway } from './buttons.ts';
import { headOf } from './head.ts';
import { lineOf, type Shape } from './line.ts';
import type { Place } from './linePlace.ts';
import type { StageDrawing } from './model.ts';
import type { StageList } from './more.ts';
import { netOf } from './net.ts';
import { pictureOf } from './picture.ts';
import { mostUrgent, notAnswering, warningSentence, withPause, type StageSentence } from './sentence.ts';
import { stopsOf } from './stops.ts';
import { inOrder, type Page, type StageValue } from './values.ts';

export interface Told {
  /** What the stage itself has to say. A warning on the route, a pause and a page that has lost the core come before it. */
  says: (StageSentence | null)[];
  list: StageList;
  /** In their order: the first that is there is the large one. */
  values: (StageValue | null)[];
  /** The large value where none can be read. */
  none: { wire: string; label: string; sign: string };
  place: Place;
  shape: Shape;
}

export function drawingOf(s: Snapshot, page: Page, { says, list, values, none, place, shape }: Told): StageDrawing {
  const line = lineOf(s, page, place, shape), there = inOrder(s, page, list, ...values);
  return {
    sentence: page.lost ? notAnswering(s, page) : withPause(s, page, mostUrgent(warningSentence(s, page), ...says)),
    values: there.length ? there : inOrder(s, page, list, { wire: none.wire, label: none.label, figure: null, state: 'sign', sign: none.sign, more: { title: list.title, rows: [] } }),
    buttons: { filled: null, quiet: stepAway(s, page), link: null },
    list, stops: stopsOf(s, page, line.nodes, line.aircraft.at), line, picture: pictureOf(line, headOf(s), live.toGo(s) ?? null), net: netOf(s, page, false), activity: null,
  };
}
/** In the air nothing is left to read only where the sim gives nothing at all. */
export const NO_LEVEL = { wire: 'air.level', label: 'Level', sign: 'no reading' };
