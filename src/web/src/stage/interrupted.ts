// A flight that was interrupted: what was saved, where the aircraft was last, and what each of the two answers does. Nothing here is of now.
import { cannotTell, lastPosition, resumeNote, stagesFlown } from '../recoveryWords.ts';
import type { Interruption, Snapshot, ValueReason } from '../state.ts';
import { ask, reasonText, simNotLinkedYet, stageName } from '../viewModel.ts';
import { altitudeText, degreesText, durationText, formatNumber, formatTime } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import type { StageButtons } from './buttons.ts';
import { forkOf, forksOf, restsAt } from './fork.ts';
import { headOf } from './head.ts';
import type { StageDrawing } from './model.ts';
import { lineOf } from './line.ts';
import { AT_STAND, TAXI_IN, TAXI_OUT, type Place } from './linePlace.ts';
import { row, type StageList, type StageRow } from './more.ts';
import { pictureOf, type StagePicture } from './picture.ts';
import { notAnswering, type StageSentence } from './sentence.ts';
import type { Page, StageValue } from './values.ts';

export const interrupted = (s: Snapshot): boolean => !!live.interruption(s) && ['open', 'interrupted'].includes(live.status(s) ?? '');

/** MSFS runs and is silent: the question stands beside what the page says, and hides nothing. */
export function withHung(s: Snapshot, page: Page, d: StageDrawing): StageDrawing {
  const ask = live.hungAsk(s), flight = live.flightId(s);
  if (!ask || !flight || page.lost) return d;
  const args = { flight, since: ask.since }, press = (id: 'wait' | 'crashed', label: string) => ({ press: `hung.${id}`, label, icon: null, args, disabled: false });
  return { ...d, over: [{ key: 'hung', sentence: { tone: 'turn', icon: 'needs-you', text: 'Did MSFS crash?' }, filled: press('wait', 'Keep waiting'), quiet: press('crashed', 'It crashed'), ways: [], copies: [], wrong: false }, ...(d.over ?? [])] };
}

/** The question before the flight is ended: what is kept, what is not there, and what happens to what came after. */
export interface EndQuestion { title: string; text: string; keep: string; go: string; limits: { icon: string; head?: string; text: string }[] }
export interface InterruptedDrawing {
  /** Which question this is: another one is asked anew. */
  key: string;
  sentence: StageSentence; values: StageValue[]; list: StageList; buttons: StageButtons; picture: StagePicture;
  /** The last position, to be copied. Null where it is not known, and while Resume was not pressed. */
  position: string | null;
  end: EndQuestion & { args: { flight: string; question: Interruption } };
}

/** Where the aircraft is held when this page never saw it placed, by the stage before it. */
const shapes: Record<string, { at: number; ground?: true }> = {
  taxiOut: { at: TAXI_OUT, ground: true }, climb: { at: 3.7 }, cruise: { at: 7.3 }, descent: { at: 10.4 }, approach: { at: 11.9 }, taxiIn: { at: TAXI_IN, ground: true },
};
const STAND = { at: AT_STAND, ground: true as const };
/** Where a flight stands on the line whose stage is not known now, by the last stage that was. */
export const lastStage = (id: string | null | undefined) => shapes[id ?? ''] ?? STAND;

function lastSeen(i: Interruption, position: string | null, list: StageList): StageValue[] {
  const seen = i.lastSeen, level = seen && altitudeText(seen.pressureAltitudeFt, seen.altitudeFt);
  if (!seen) return [];
  // The sentence gives the time for all of them.
  const old = { state: 'stale', at: seen.at, said: true } as const, more: StageList = { title: '', rows: [] };
  const all: (StageValue | null)[] = [
    level ? { ...old, more, wire: 'int.level', label: 'Last level', figure: level.text, ...(level.unit && { unit: level.unit }) } : null,
    seen.headingMagneticDeg === null ? null : { ...old, more, wire: 'int.heading', label: 'Heading', figure: degreesText(seen.headingMagneticDeg) },
    seen.groundSpeedKt === null ? null : { ...old, more, wire: 'int.speed', label: 'Ground speed', figure: formatNumber(seen.groundSpeedKt), unit: 'kt' },
  ];
  // The place is long: it stands whole under the large value, and is that one itself only where nothing else was read.
  const [lead, ...others] = all.filter((v) => v !== null);
  if (!lead) return position ? [{ ...old, wire: 'int.position', label: 'Last position', figure: position, code: true, lead: true, more: list }] : [];
  return [{ ...lead, lead: true, more: list, ...(position && { under: { wire: 'int.position', text: `at ${position}` } }) }, ...others];
}

const NO_AUTOPILOT = "This aircraft doesn't report its autopilot.";
/** Why the autopilot is not known, for every reason the core can give. `noNames` is of the flaps alone: here it is not reported, too. */
const unknownAutopilot: Record<ValueReason, (s: Snapshot) => string> = {
  simOff: (s) => `${reasonText(s, 'simOff')}.`, notDriven: () => 'Not seen on yet in this flight.', notReported: () => NO_AUTOPILOT, noNames: () => NO_AUTOPILOT,
};

/** What stands beside the last values: how long and how far it had flown, its track, and the autopilot. Up to the interruption, or to the last reading where wayPoint tracks again. */
function flownSoFar(s: Snapshot, i: Interruption): StageRow[] {
  const up = live.takeOffAt(s), flown = live.flown(s), track = live.track(s), v = live.autopilot(s), until = i.landedAt ?? (i.recordingSince && live.simReadAt(s)) ?? i.lastSeen?.at ?? i.at;
  if (!up) return [];
  return [
    row('more.air', 'In the air', durationText(Math.max(0, Date.parse(until) - Date.parse(up)))), ...(flown == null ? [] : [row('more.flown', 'Flown', `${formatNumber(flown)} NM`)]), ...(track == null ? [] : [row('more.track', 'Track, true', degreesText(track))]),
    ...(i.landedAt ? [] : [v?.state !== 'unavailable' && typeof v?.value === 'boolean' ? row('air.autopilot', 'Autopilot', [v.value ? 'On' : 'Off', v.at && `read ${formatTime(v.at)}`].filter(Boolean).join(', ')) : row('more.why', 'Autopilot, not known', unknownAutopilot[v?.reason ?? 'notReported'](s))]),
  ];
}

/** The first thing to do while the sim is not there. */
const load = (s: Snapshot): string => (live.sim(s) !== 'off' ? 'Use the World Map in MSFS. wayPoint will see it.'
  : simNotLinkedYet(s) ? 'Waiting for MSFS to connect. Then use the World Map. wayPoint will see it.' : 'Start MSFS, then use the World Map. wayPoint will see it.');

export function interruptedOf(s: Snapshot, page: Page): InterruptedDrawing | null {
  const i = live.interruption(s), flight = live.flightId(s), asked = ask(s);
  if (!i || !flight || !asked || !interrupted(s)) return null;
  const at = formatTime(i.at), started = formatTime(live.startedAt(s)!), position = lastPosition(s), args = { flight, question: i }, [what, why] = cannotTell[i.cause], before = i.stageBefore && stageName(i.stageBefore);
  const list: StageList = { title: 'What wayPoint knows', rows: [
    row('int.board', 'Recorded', i.offBlocksAt ? `Off blocks ${formatTime(i.offBlocksAt)} to ${at}` : `${started} to ${at}`), row('int.board', 'Phases', stagesFlown(i)),
    ...(i.lastSeen ? [row('int.board', 'Last seen', formatTime(i.lastSeen.at))] : []), ...(i.recordingSince ? [row('int.board', 'Tracking again', `Since ${formatTime(i.recordingSince)}`)] : []), ...flownSoFar(s, i),
    row('int.board', what, why), row('int.board', 'Resume flight', resumeNote(i)),
  ] };
  const far = i.elsewhere;
  const shape = lastStage(i.stageBefore), last = page.last?.flight === flight && (page.last.forks ?? 0) === forksOf(s) ? page.last : null, place: Place = { at: last?.at ?? restsAt(s, shape.at), placed: false };
  const line = { ...lineOf(s, page, place, { ground: shape.ground, along: null }), fork: forkOf(s, i.stageBefore === 'prepare', { page }) }, end = { label: 'End as incomplete', press: 'int.ask', icon: null, args: {}, disabled: page.lost };
  // The core refuses an answer to a question that is another one by now, so the one that is shown goes with it.
  return {
    key: `${flight} ${i.at} ${i.cause} ${i.resumeWaiting} ${!!far}`,
    sentence: page.lost ? notAnswering(s, page) : i.resumeWaiting
      ? { tone: 'turn', icon: 'hand', text: 'Load your aircraft at the last position.', second: `${far ? `${standsAt(far)} ` : ''}${load(s)} The time from ${at} stays marked as not recorded.` }
      : i.heldUntil ? { tone: 'plain', icon: null, text: `This flight was interrupted at ${at}.`, second: `${causes[i.cause]} wayPoint saved the flight up to that moment. It asks what to do after the critical phase, by ${formatTime(i.heldUntil)} at the latest.` }
      : far ? { tone: 'turn', icon: 'needs-you', text: standsAt(far), second: `${seenFrom(far)} ${resumes(i)}` }
      : { tone: 'turn', icon: 'needs-you', text: `This flight was interrupted at ${at}.`, second: `${causes[i.cause]} wayPoint saved the flight up to that moment. ${resumes(i)}` },
    values: lastSeen(i, position, list), list, picture: pictureOf(line, headOf(s), null), position,
    buttons: i.heldUntil ? { filled: null, quiet: end, link: null } : i.resumeWaiting
      ? { filled: position ? { label: 'Copy position', press: 'int.copy', icon: 'copy', args: {}, disabled: false } : null, quiet: end, link: null }
      : { filled: { label: far ? "I'll load it there" : 'Resume flight', press: 'int.resume', icon: 'play', args, disabled: page.lost }, quiet: end, link: null },
    end: {
      args, title: 'End this flight as incomplete?', keep: 'Keep the flight', go: 'End as incomplete',
      text: `The flight is kept as incomplete, with what was recorded from ${started} to ${at}. You can't resume it afterwards.`,
      limits: [
        { icon: 'record', head: 'Kept:', text: `track, times and phases${before ? ` up to ${before}` : ''}.` },
        { icon: 'minus', head: 'Not there:', text: i.landedAt ? 'the rest of the flight, and so no score.' : 'a landing, the rest of the flight, and so no score.' },
        ...asked.consequences.map((text) => ({ icon: 'info', text })),
      ],
    },
  };
}

const causes = { simClosed: 'MSFS stopped.', coreRestart: 'wayPoint was closed.', flightReplaced: 'The flight in MSFS changed.' };
const standsAt = ({ airport, nm }: NonNullable<Interruption['elsewhere']>): string => airport ? `Your aircraft is at ${airport}.` : `Your aircraft is ${formatNumber(nm)} NM from the last position.`;
const seenFrom = ({ nm, seenInAir }: NonNullable<Interruption['elsewhere']>): string => seenInAir ? `This flight was last seen in the air, ${formatNumber(nm)} NM from there.` : `This flight was last seen ${formatNumber(nm)} NM from there.`;
/** The first of what Resume does; the rest is in the list. */
const resumes = (i: Interruption): string => resumeNote(i).split('. ')[0].replace(/\.?$/, '.');
