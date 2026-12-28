// The page of one flight: its top as on Insights, what was told and what came, the landing in parts and on the runway, its pauses, and the
// real flight. The core judges it by the flights before it (Insights/FlightPage.cs); what can't be told says why.
import type { Sub } from '../../book.ts';
import { pointsText, REASON_WORDS, whyOf as partWhy } from '../../score.ts';
import type { Debrief, FlightPage, Gap, Insights, MeasureId, Part, PartId, Reason, Score, ToldSide } from '../../state.ts';
import { stageName } from '../../viewModel.ts';
import { formatNumber, formatTime, shortDate } from '../../wire/format.ts';
import { flownRoute, tabNames } from '../logbook.ts';
import { headOf, heroOf, type LastFlight } from './last.ts';
import { measuredBy } from './measured.ts';
import { USUAL_RULE } from './measures.ts';
import { G_METHOD, limitSay, touchOf } from './touch.ts';

export const unknown = 'not known', LATER = 'Not worked out yet.';
const NONE_KEPT = 'not kept';
export const words = {
  title: 'Flight', unread: "This flight can't be read now.", again: 'Try again', open: 'Open debrief', before: 'Flight before', after: 'Flight after', how: 'How this is measured',
  told: 'Told and met', runway: 'On the runway', gaps: 'Pauses and lost contact', real: 'The real flight', table: ['Value', 'You', 'Real flight'] as [string, string, string],
  parts: 'The parts of the landing score', partsHead: ['Part', 'Points', 'Why'] as [string, string, string],
};
/** With its year always: a year later it reads as it does today. */
export const dayOf = (date: string) => `${shortDate(`${date}T00:00:00Z`)} ${date.slice(0, 4)}`;
/** Why something is missing. Without a reason it is still to come. */
export const whyOf = (reason: Reason | null) => (reason ? REASON_WORDS[reason] : LATER);

const dayOfFlight = (book: Insights['logbook'], id: string) => { const row = book.find((r) => r.id === id); return row && dayOf(row.date); };
/** Where the way back leads, by its name; to a flight that this one was opened from, by its day. */
export const backTo = ({ tab, key, set, flight }: Sub, book: Insights['logbook'] = []): string => (flight && dayOfFlight(book, flight)) ?? (set ? 'These flights' : null) ?? key ?? (tab in tabNames ? tabNames[tab as keyof typeof tabNames] : tabNames.logbook);

/** The top of the page. Of the book it counts only what was there up to this flight: a later one changes none of its words. Only a scenery
 * that several landings show to lie beside wayPoint's data takes the centreline from the old ones too, here as in the debrief and the logbook. */
export function flightHero({ flight: row, usual, account }: FlightPage, d: Debrief | null, view: Insights, pressed: MeasureId | null = null): LastFlight {
  const at = view.logbook.findIndex((r) => r.id === row.id), types = new Set(view.logbook.slice(Math.max(at, 0)).map((r) => r.aircraft)).size;
  return heroOf({ row, d, last: { usual, account } }, { band: view.band, types, waiting: view.waiting }, dayOf(row.date), view, pressed);
}
/** Before it is read, from its row in the logbook. */
export function flightHead(view: Insights, id: string): string {
  const row = view.logbook.find((r) => r.id === id);
  return row ? headOf(dayOf(row.date), row, null) : words.title;
}

// ---- Told and met

export interface Line { id: string; name: string; text: string; /** Nothing to look at: "none told, none came". */ quiet?: true; note?: string }
const notesOf = (...reasons: (Reason | null | false)[]) => { const all = [...new Set(reasons.filter((r) => r !== false).map(whyOf))]; return all.length ? { note: all.join(' ') } : {}; };
export const alongText = (kt: number) => (kt === 0 ? 'none' : `${Math.abs(kt)} kt ${kt > 0 ? 'behind' : 'ahead'}`);

function windLine({ wind: { told, met, ofOneWay } }: FlightPage): Line {
  const side = ({ value }: ToldSide) => (value === null ? unknown : alongText(value)), base = { id: 'wind', name: 'Wind on the way' };
  if (told.value === null && met.value === null) return { ...base, text: unknown, ...notesOf(told.reason, met.reason) };
  const missing = notesOf(told.value === null && told.reason, met.value === null && met.reason);
  return { ...base, text: `told ${side(told)}, met ${side(met)}`, ...(!missing.note && !ofOneWay ? { note: 'The two are not of the same way.' } : missing) };
}
/** Storms and rough air: each side is said only where it was read. */
function weatherLine(id: string, name: string, told: ToldSide, met: ToldSide): Line {
  const base = { id, name }, notes = notesOf(told.value === null && told.reason, met.value === null && met.reason);
  if (told.value === null && met.value === null) return told.reason === 'notKept' && met.reason === 'notKept' ? { ...base, text: NONE_KEPT, quiet: true } : { ...base, text: unknown, quiet: true, ...notes };
  if (told.value === null) return { ...base, text: `${met.value ? 'came' : 'none came'}, ${told.reason === 'notKept' ? 'what was told not kept' : 'what was told not known'}`, ...(told.reason !== 'notKept' && notes) };
  if (met.value === null) return { ...base, text: `${told.value ? 'told' : 'none told'}, what came not known`, ...notes };
  if (told.value) return { ...base, text: met.value ? 'told, came' : 'told, did not come' };
  return met.value ? { ...base, text: 'not told, came' } : { ...base, text: 'none told, none came', quiet: true };
}
function runwayLine({ place: { runway, planned, pointReason }, wind }: FlightPage): Line {
  const noPlan = !planned && (wind.reason === 'noPlan' || wind.reason === 'planUnread') && wind.reason, notes = [noPlan ? whyOf(noPlan) : !planned && 'The plan names no runway.', !runway && pointReason && whyOf(pointReason)].filter(Boolean);
  return { id: 'runway', name: 'Runway in the plan', text: !planned && !runway ? unknown : `${planned ?? unknown}, ${runway ? `landed on ${runway}` : 'the one landed on not known'}`, ...(notes.length && { note: [...new Set(notes)].join(' ') }) };
}
export const toldRows = (page: FlightPage): Line[] => {
  const { weather: w, place: { across, acrossReason } } = page;
  return [
    windLine(page), weatherLine('storm', 'Storm at landing', w.stormTold, w.stormMet), weatherLine('rough', 'Rough air', w.roughTold, w.roughMet), runwayLine(page),
    { id: 'across', name: 'Across at touchdown', text: across === null ? unknown : across === 0 ? 'none' : `${Math.abs(across)} kt`, ...(across === null && notesOf(acrossReason)) },
  ];
};

// ---- The scores

const PARTS: Partial<Record<PartId, string>> = { stable: 'Stable', touchdown: 'Touchdown', attitude: 'Pitch and bank', aiming: 'Aiming', centreline: 'Centreline' };
export interface ScoreTold {
  title: string; none: string | null;
  parts: { id: PartId; name: string; got: number | null; max: number; points: string | null; of: string; why?: string }[];
  /** The part that lost most: it is open first. */
  open: PartId | null; flight: Line;
}
const NO_TOTAL = 'A score starts with your fourth flight on a type.';
const noneText = ({ state, of, parts }: Score) => (state === 'partsOnly' ? NO_TOTAL : parts.some((p) => p.points === null && p.reason === null) ? LATER : `None of the ${of} parts could be measured.`);
export function scoreOf({ landing, score }: FlightPage, d: Debrief | null): ScoreTold {
  const lost = (p: Part) => p.max - (p.points ?? p.max);
  // A recording that judges the part otherwise is of another flight, or was read before this page was worked out: it has no reason for these points.
  const same = (p: Part) => d?.landing?.parts.some((q) => q.id === p.id && q.points === p.points);
  const parts = landing.parts.map((p) => {
    const why = p.points === null ? whyOf(p.reason) : d && same(p) ? partWhy(d, p, true) : '';
    return { id: p.id, name: PARTS[p.id] ?? p.id, got: p.points, max: p.max, points: p.points === null ? null : pointsText({ points: p.points, max: p.max }), of: `of ${p.max}`, ...(why && { why }) };
  });
  const told = landing.parts.filter((p) => p.points !== null), scored = score.state === 'scored';
  return {
    title: landing.state === 'scored' ? `Landing score ${landing.number}` : 'Landing score', none: landing.state === 'scored' ? null : noneText(landing), parts,
    open: told.length ? told.reduce((most, p) => (lost(p) > lost(most) ? p : most)).id : null,
    flight: { id: 'flight', name: 'Flight score', text: scored ? `${score.number} of 100` : score.state === 'partsOnly' ? 'no total yet' : unknown, ...(!scored && noneText(score) !== noneText(landing) && { note: noneText(score) }) },
  };
}

// ---- On the runway

const capital = (text: string) => text.charAt(0).toUpperCase() + text.slice(1);
export function runwayOf(page: FlightPage, view: Insights) {
  const { flight: row, place: { point, side, exact, across, ahead, pointReason, sideReason, acrossReason } } = page, about = exact ? '' : 'about ', touch = touchOf(row, view.band);
  const past = point === null ? null : `${about}${formatNumber(Math.abs(point))} ft ${point < 0 ? 'before' : 'past'} the threshold`;
  const off = side === null ? null : side === 0 ? `${about}on the centreline` : `${about}${formatNumber(Math.abs(side))} ft ${side > 0 ? 'right' : 'left'} of the centreline`;
  const place = [past, off].filter(Boolean).join(', '), wind = [ahead ? `${Math.abs(ahead)} kt ${ahead > 0 ? 'ahead' : 'behind'}` : null, across ? `${Math.abs(across)} kt from the ${across > 0 ? 'left' : 'right'}` : null].filter(Boolean).join(', ');
  const empty = past ? '' : `Where it touched down is not known. ${whyOf(pointReason)}`;
  return {
    label: `The runway from above, with this landing${past ? ` ${place}` : ''}.`, empty,
    landings: [{ id: row.id, name: `${dayOf(row.date)}, ${flownRoute(row)}`, past: point, side, touch: touch?.by === 'g' ? (touch.held ? 'soft' as const : 'firm' as const) : null, place, figure: touch ? `${touch.figure} ${touch.unit}` : 'not recorded' }],
    // The figures of the drawing in words, and the wind there.
    say: !past ? null : off ? `${capital(place)}.` : `${capital(past)}. How far off the centreline is not known. ${whyOf(sideReason)}`,
    wind: across === null && ahead === null ? `The wind at touchdown is not known. ${whyOf(acrossReason)}` : `The wind at touchdown: ${wind || 'none along or across'}.`,
  };
}
export const runwayWords = {
  signs: { newest: 'this landing', soft: 'soft or good', firm: 'firm or hard', none: 'touchdown not recorded', along: 'centreline not known' }, head: ['Flight', 'Place', 'Touchdown'] as [string, string, string],
  words: { threshold: 'threshold', short: '0', unit: 'ft', larger: ['Landing from the left. Sideways is drawn', 'times larger.'] as [string, string], beyond: 'Beyond the drawing:', more: ['', ''] as [string, string], together: { of: '', place: '', spot: '', next: '', enter: '' } },
};

// ---- What broke in, and the real flight

const KINDS: Record<Gap['kind'], string> = { paused: 'Paused', away: 'Away', noContact: 'No contact with the sim' };
export interface GapsTold { rows: Line[]; say: string | null; older: string | null }
export function gapsOf({ gaps }: FlightPage): GapsTold {
  if (!gaps) return { rows: [], say: REASON_WORDS.unreadable, older: null };
  return {
    rows: gaps.all.map(({ kind, stage, from, to }, i) => {
      const minutes = Math.round((Date.parse(to) - Date.parse(from)) / 60_000), name = stage && stageName(stage);
      return { id: `${i}`, name: KINDS[kind], note: `${name ? `${name}, ` : ''}${formatTime(from)} to ${formatTime(to)}`, text: minutes ? `${formatNumber(minutes)} min` : 'under 1 min' };
    }),
    say: gaps.all.length ? null : 'None.', older: gaps.onlyLastAway ? 'Before 1.0.14 only the last time away was kept.' : null,
  };
}

const TOPICS: Record<string, string> = { airTime: 'Air time', distance: 'Distance flown', climb: 'Time to top of climb', descent: 'Time from top of descent' };
export interface RealTold { who: string | null; rows: { id: string; name: string; yours: string; real: string; missing: boolean }[]; sentences: string[]; none: string | null }
export function realOf({ real: { number, type, compared, rows, sentences } }: FlightPage): RealTold {
  const figure = (value: number | null, unit: string) => (value === null ? unknown : `${formatNumber(Math.round(value))} ${unit}`), empty = !rows.length && !sentences.length;
  return {
    who: [number, type].filter(Boolean).join(', ') || null, rows: rows.map((r) => ({ id: r.topic, name: TOPICS[r.topic] ?? r.topic, yours: figure(r.yours, r.unit), real: figure(r.real, r.unit), missing: r.real === null })),
    // Kept lines of an older form, as they stand.
    sentences: sentences.map((s) => s.replace(/can't tell/g, unknown)), none: !empty ? null : compared ? 'Nothing of it was kept that can be set side by side.' : 'Not compared on this flight.',
  };
}

/** How it is measured, and as of this flight: nothing in it goes by the flights after it. */
export const howFlight = (page: FlightPage, view: Insights) => {
  const { flight } = page, type = view.types.find((t) => t.key === flight.aircraft);
  const measure = measuredBy(view, `${USUAL_RULE} Told is what the plan and the briefing had before the flight, met is what was recorded on it. `
    + `Touchdown point and centreline are worked out from the recording and wayPoint's list of runways where the sim gave no place, and are then about. ${G_METHOD}${type ? ` ${limitSay(type.name ?? 'Type not told', type.limit)}` : ''}`, { footer: true });
  return { link: words.how, title: words.title, measure: { ...measure, age: `This flight, ${dayOf(flight.date)}` } };
};
