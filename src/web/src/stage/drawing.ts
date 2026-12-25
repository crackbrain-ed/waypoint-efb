// What every stage gives the page, put together the same way: a stage names its sentence, its values, its list and the shape of its line.
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import { atcOf, callOf } from './atc.ts';
import { stepAway, type StageButton } from './buttons.ts';
import { dropped, droppedRows, droppedSentence, reconnect, stayOff } from './dropped.ts';
import { headOf } from './head.ts';
import { lineOf, type Shape } from './line.ts';
import type { Place } from './linePlace.ts';
import type { StageDrawing } from './model.ts';
import { planRow, type StageList } from './more.ts';
import { netOf } from './net.ts';
import { pictureOf } from './picture.ts';
import { mostUrgent, notAnswering, warningSentence, withPause, type StageSentence } from './sentence.ts';
import { byItself, selfRows, silentRows } from './self.ts';
import { stopsOf } from './stops.ts';
import { trouble } from './trouble.ts';
import { ageOf, inOrder, type Page, type StageValue } from './values.ts';
import { waysOf } from './ways.ts';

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

export function drawingOf(s: Snapshot, page: Page, { says, list: stage, values: own, none, place, shape }: Told): StageDrawing {
  const line = lineOf(s, page, place, shape), gone = dropped(s), told = callOf(s), call = gone ? null : told, atc = atcOf(s, page), flight = live.flightId(s), fuel = own.find((v) => v?.wire === 'air.fuel');
  // Without the connection nobody can be answered: what was sent stays in the list. Else the frequency to call leads, and the fuel makes room for it. What has no place then is in the list.
  const leads = call?.value, values = leads ? [leads, ...own.filter((v) => v !== fuel)] : own;
  const list: StageList = { title: stage.title, rows: [
    ...(told?.rows ?? []), ...droppedRows(s), ...(call || gone ? atc?.value.more.rows ?? [] : []), ...(leads && fuel?.figure ? planRow('air.fuel', 'Fuel', `${fuel.figure} kg`) : []), ...silentRows(s), ...stage.rows, ...selfRows(s),
  ] };
  const clear: StageButton | null = told && flight ? { press: 'atc.clear', label: 'Clear', icon: null, args: { flight }, disabled: page.lost } : null, there = inOrder(s, page, list, ...values);
  return {
    sentence: page.lost ? notAnswering(s, page) : withPause(s, page, trouble(s) ?? mostUrgent(droppedSentence(s), call?.sentence ?? null, warningSentence(s, page), ...says, byItself(s))),
    values: there.length ? there : inOrder(s, page, list, { wire: none.wire, label: none.label, figure: null, state: 'sign', sign: none.sign, more: { title: list.title, rows: [] } }),
    buttons: { filled: reconnect(s, page), quiet: stepAway(s, page), link: stayOff(s, page) ?? (gone ? null : clear) },
    list, stops: { ...stopsOf(s, page, line.nodes.filter((n) => !shape.before?.nodes.includes(n)), line.aircraft.at), ...shape.before?.stops }, line, picture: pictureOf(line, headOf(s), live.toGo(s) ?? null), net: netOf(s, page), activity: null,
    atc: atc && !call && !gone ? { ...atc, value: ageOf(s, page, atc.value) } : null, calls: !!call && !page.lost, clear: gone ? clear : null, ways: waysOf(s, page),
  };
}
/** In the air nothing is left to read only where the sim gives nothing at all. */
export const NO_LEVEL = { wire: 'air.level', label: 'Level', sign: 'no reading' };
