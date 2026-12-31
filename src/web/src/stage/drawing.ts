// What every stage gives the page, put together the same way: a stage names its sentence, its values, its list and the shape of its line.
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import { altimeterSentence, settingRows } from './altimeter.ts';
import { briefSentence } from './footList.ts';
import { awayOf, canAnswer } from './away.ts';
import { atcOf, callOf } from './atc.ts';
import { stepAway, type StageButton } from './buttons.ts';
import { dropped, droppedRows, droppedSentence, reconnect, stayOff } from './dropped.ts';
import { endsOf } from '../flightPage.ts';
import { goingLine } from './fork.ts';
import { goingSays, goingStops } from './going.ts';
import { lineOf, type Shape } from './line.ts';
import type { StageQuestion } from './dispatch.ts';
import type { Place } from './linePlace.ts';
import type { StageDrawing } from './model.ts';
import { planRow, underRows, type StageList } from './more.ts';
import { netOf } from './net.ts';
import { pictureOf } from './picture.ts';
import { planSource } from './planPart.ts';
import { mostUrgent, notAnswering, unheard, warningSentence, withPause, type StageSentence } from './sentence.ts';
import { byItself, selfRows, silentRows } from './self.ts';
import { stepOf } from './step.ts';
import { stopsOf } from './stops.ts';
import { trouble } from './trouble.ts';
import { ageOf, inOrder, type Page, type StageValue } from './values.ts';
import { waysOf } from './ways.ts';

export interface Told {
  /** What the stage itself has to say. A wrong altimeter, a warning on the route, a pause and a page that has lost the core come before it. */
  says: (StageSentence | null)[];
  list: StageList;
  /** In their order: the first that is there is the large one. */
  values: (StageValue | null)[];
  /** The large value where none can be read. */
  none: { wire: string; label: string; sign: string };
  place: Place;
  shape: Shape;
}

/** The values with a time of the line, by the stop it is of. */
const TIMES: Partial<Record<string, string>> = { 'dis.dep': 'off', 'std.off': 'off', 'txo.toff': 'to', 'air.tod': 'tod', 'air.eta': 'ld', 'txi.onb': 'on' };
export const question = (key: string, sentence: StageSentence, ways: StageButton[] = []): StageQuestion => ({ key, sentence, filled: null, quiet: null, ways, copies: [], wrong: false });

export function drawingOf(s: Snapshot, page: Page, { says, list: stage, values: own, none, place, shape }: Told): StageDrawing {
  const line = goingLine(lineOf(s, page, place, shape)), gone = dropped(s), told = callOf(s), away = awayOf(s, page, line.aircraft.at), off = gone || !!away, call = off && !canAnswer(s) ? null : told, shows = !call && !gone && (!away || away.atc), atc = atcOf(s, page, shows), flight = live.flightId(s), fuel = own.find((v) => v?.wire === 'air.fuel');
  // Without the connection nobody can be answered: what was sent stays in the list. Else the frequency to call leads, and the fuel makes room for it. What has no place then is in the list.
  // While still or again connected in a time away a controller can call too: the call stands beside the step (dispatch.ts), its frequency for the one of the station here.
  const leads = call?.value, values = away ? (leads ? [leads, ...away.values(own.filter((v) => v !== fuel)).filter((v) => v?.wire !== 'atc.here')] : away.values(own)) : leads ? [leads, ...own.filter((v) => v !== fuel)] : own;
  const list: StageList = { title: stage.title, rows: [
    ...(told?.rows ?? []), ...droppedRows(s), ...(away?.rows ?? []), ...(shows ? [] : atc?.value.more.rows ?? []), ...(leads && fuel?.figure ? planRow('air.fuel', 'Fuel', `${fuel.figure} ${fuel.unit}`) : []), ...(none.wire === 'air.level' && !values.some((v) => v?.wire === 'air.level') ? settingRows(s, page) : []), ...silentRows(s), ...stage.rows, ...selfRows(s),
  ], ...underRows(stage) };
  const clear: StageButton | null = told && flight ? { press: 'atc.clear', label: 'Clear', icon: null, args: { flight }, disabled: page.lost } : null, there = inOrder(s, page, list, ...values);
  // Where a value has the time of a stop, or the name under it, the stop has none. A countdown is no time.
  const timed = ({ id }: { id: string }) => there.some((v) => TIMES[v.wire] === id && (v.unit === 'Z' || (v.wire === 'std.off' && !!v.under))), named = ({ note }: { note: string | null }) => note !== null && there.some((v) => v.figure === note);
  const drawn = { ...line, nodes: line.nodes.map((n) => (timed(n) || named(n) ? { ...n, time: timed(n) ? null : n.time, note: named(n) ? null : n.note } : n)) };
  // An altimeter that is wrong is wrong now, so it is said before the warning on the route, which may stand for an hour.
  const cautions = [altimeterSentence(s, page), warningSentence(s, page)];
  // What a time away says is the pilot's next step. Only while nothing is wanted does a caution come before it.
  const aside = away?.sentence.tone === 'plain' && live.awayStep(s) === 'away' ? mostUrgent(...cautions, away.sentence) : away?.sentence;
  // Before the flight moves the ask to connect says what to do about a lost connection: that it is lost is in the head and in the list.
  const connects = gone && !live.away(s) ? stepOf(s, page) : null, cut = connects && [connects, ...(connects.also ?? [])].some((x) => x.key === 'connect') ? null : droppedSentence(s);
  const rest = aside ?? mostUrgent(cut, gone ? null : call?.sentence ?? null, ...cautions, ...goingSays(s, page, says), byItself(s)) ?? (gone || page.lost || unheard(s) ? null : briefSentence(s)), wrong = trouble(s);
  // Where nothing else speaks the first line of the brief does. All of it is in the list of its airport.
  // What is wrong with wayPoint itself comes first. What needs the pilot, and every step off the network, stands beside it with its presses.
  const both = !!wrong && !!rest && (off || rest.tone === 'turn');
  const over = page.lost ? [] : [...(off && call && clear ? [question('call', call.sentence, [clear])] : []), ...(both ? [question('trouble', wrong!)] : [])];
  return {
    sentence: page.lost ? notAnswering(s, page) : withPause(s, page, both ? rest : wrong ?? rest, !!away),
    values: there.length ? there : inOrder(s, page, list, { wire: none.wire, label: none.label, figure: null, state: 'sign', sign: none.sign, more: { title: list.title, rows: [] } }),
    // Not while a controller waits, nor where nothing of the sim could call the pilot back: it stays in the menu of the online state.
    buttons: away?.buttons ?? { filled: reconnect(s, page), quiet: call || unheard(s) ? null : stepAway(s, page), link: stayOff(s, page) ?? (gone ? null : clear) },
    list, planSource: planSource(s), stops: { ...goingStops(s, stopsOf(s, page, line.nodes.filter((n) => !shape.before?.nodes.includes(n)), line.aircraft.at)), ...shape.before?.stops }, line: drawn, picture: pictureOf(drawn, endsOf(s), live.toGo(s) ?? null), net: netOf(s, page), activity: null,
    atc: atc && shows ? { ...atc, value: ageOf(s, page, atc.value) } : null, calls: !!call && !page.lost, clear: off && (!call || page.lost) ? clear : null, ...(over.length > 0 && { over }), ways: waysOf(s, page), ...(away && { step: away.step }),
  };
}
/** In the air nothing is left to read only where the sim gives nothing at all. */
export const NO_LEVEL = { wire: 'air.level', label: 'Level', sign: 'no reading' };
