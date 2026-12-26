// The altimeter beside the level: what it is set to, and what to set instead where the core says that it is wrong. wayPoint reads it and
// sets nothing. The core gives a setting only once it was seen to follow the aircraft; before that, and while it is old, it is "not read".
import type { AltimeterSetting, Snapshot } from '../state.ts';
import { formatAge } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import { from, measured, row, type StageRow } from './more.ts';
import type { StageSentence } from './sentence.ts';
import { placedNow, type Page, type StageValue } from './values.ts';

const NOT_READ = 'not read';
const HPA_PER_INHG = 33.8639;
/** The setting while it is read now. An old one is none: the pilot may have turned the knob since. */
const readNow = (s: Snapshot, page: Page): AltimeterSetting | null => (placedNow(s, page).state === 'ok' ? live.altimeter(s) ?? null : null);

/** In inches where the nearer airport reports those, else in hPa. */
const figureOf = (a: AltimeterSetting) => (a.qnhInHg != null ? (a.hpa / HPA_PER_INHG).toFixed(2) : String(Math.round(a.hpa)));
/** What the nearer airport reports, as it reports it. */
const reported = (a: AltimeterSetting): string | null => a.qnhInHg?.toFixed(2) ?? a.qnhHpa?.toString() ?? null;

/** "STD", "QNH 1013", "QFE 990". One that fits none of the three has its figure alone. */
export function altimeterTag(s: Snapshot, page: Page): NonNullable<StageValue['tag']> {
  const a = readNow(s, page);
  if (!a) return { wire: 'air.alt', text: NOT_READ, muted: true };
  const figure = figureOf(a), text = { std: 'STD', qnh: `QNH ${figure}`, qfe: `QFE ${figure}`, other: a.qnhInHg != null ? `${figure} inHg` : `${figure} hPa` }[a.kind];
  return { wire: 'air.alt', text, muted: false, ...(a.wrong && { tone: 'caution', icon: 'gauge', said: 'wrong now' }) };
}

/** Why nothing is read, or what the airport reports beside it and how the setting is read. */
export function altimeterRows(s: Snapshot, page: Page): StageRow[] {
  const a = readNow(s, page);
  if (!a) return [row('more.why', 'Altimeter, not read now', placedNow(s, page).state === 'ok' ? 'It shows once wayPoint has seen the setting change in this flight. Not every aircraft passes it on.' : 'An old setting is not shown.')];
  const qnh = reported(a);
  const wrong = altimeterSentence(s, page);
  // Where a call or an ask has the sentence, what to set stands here.
  return [...(wrong ? [row('air.wrongalt', 'Altimeter, wrong now', wrong.text)] : []), ...(qnh ? [row('air.alt', 'The nearer airport reports', `QNH ${qnh}`)] : []), measured("The sim's altimeter setting. wayPoint reads it and never sets it.", 'How the altimeter is read')];
}

/** In the air without a level to stand beside: what it is set to is in the list of the stage, so that nobody thinks it is watched. */
export const settingRows = (s: Snapshot, page: Page): StageRow[] => [row('air.alt', 'Altimeter', altimeterTag(s, page).text), ...altimeterRows(s, page)];

/** In the taxi it is a value of its own, and always there. */
export function altimeter(s: Snapshot, page: Page): StageValue {
  const a = readNow(s, page), base = { wire: 'txo.alt', label: 'Altimeter' } as const, rows = altimeterRows(s, page);
  if (!a) return { ...base, figure: null, state: 'sign', sign: NOT_READ, more: { title: 'Altimeter', rows } };
  const at = live.simReadAt(s), more = { title: 'Altimeter', rows: [...rows, from('the sim', at ? formatAge(at, live.now(s)) : null)] };
  return a.kind === 'other' ? { ...base, figure: figureOf(a), unit: a.qnhInHg != null ? 'inHg' : 'hPa', state: 'ok', more }
    : { ...base, tag: { wire: 'txo.alt', text: { std: 'STD', qnh: 'QNH', qfe: 'QFE' }[a.kind], muted: false }, figure: figureOf(a), state: 'ok', more };
}

/** What to set, and why, in the words of the notification (FlightSession.Altimeter.cs). */
export function altimeterSentence(s: Snapshot, page: Page): StageSentence | null {
  const a = readNow(s, page);
  if (!a?.wrong) return null;
  const qnh = reported(a), below = qnh ? `Set QNH ${qnh}. You are below the transition level.` : "Set the airport's QNH. You are below the transition level.";
  return { tone: 'caution', icon: 'gauge', text: a.wrong === 'setStandard' ? 'Set standard. You are above the transition level.' : below };
}
