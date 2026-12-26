// The weather of the part of the route being flown, in words. The sim's readings name the sim and their age, the plan's
// winds carry "plan", and what is not known is said. Pure.
import { level } from './openLeg.ts';
import type { Vital } from './flightScreen.ts';
import type { SectorWeather } from './state.ts';
import { formatNumber, formatTime, windText } from './wire/format.ts';

export interface SectorRow {
  key: string; icon: string; label: string; value: string;
  state: 'ok' | 'stale' | 'unknown' | 'plan';
  /** Of the sim's rows: "MSFS, just now". */
  source: string | null;
  /** plan, Stale, Not known or Not on the plan. */
  flag: string | null;
}
/** `strong`: it is a warning, and these words are amber. */
export interface SectorLine { icon: string; strong: string | null; text: string }
export interface SectorCardView {
  /** "Until top of climb": how far the box looks. */
  until: string | null;
  rows: SectorRow[];
  /** The waypoints that are not among the rows. */
  more: string | null;
  lines: SectorLine[]; foot: string | null;
}

const gates: Record<SectorWeather['gate'], string> = { topOfClimb: 'top of climb', topOfDescent: 'top of descent', landing: 'landing' };
const tops: Record<string, string> = { TOC: 'top of climb', TOD: 'top of descent' };

/** The sim's reading as a row. An old one carries its age in the flag. */
function simRow(v: Vital): SectorRow {
  const state = v.state === 'stale' ? 'stale' : v.value ? 'ok' : 'unknown';
  return {
    key: v.key, icon: v.icon, label: v.label, value: (v.value ?? []).map((t) => (t.unit ? `${t.text} ${t.unit}` : t.text)).join(' '), state,
    source: state === 'ok' && v.measure.age ? `MSFS, ${v.measure.age}` : 'MSFS', flag: state === 'ok' ? null : v.flag ?? null,
  };
}

function warningLine(w: SectorWeather['warnings'][number]): SectorLine {
  const near = w.near ? ` near ${w.near}` : '';
  const where = w.aheadNm <= 0 ? ` here${near}` : near || ` in ${formatNumber(w.aheadNm)} nm`;
  const height = !w.levelTold ? 'level not told' : w.topFt === null ? null : `up to ${level(w.topFt)}`;
  const time = `${w.from ? `from ${formatTime(w.from)} ` : ''}until ${formatTime(w.until)}`;
  return { icon: w.kind === 'storms' ? 'storm' : 'turbulence', strong: w.kind === 'storms' ? 'Thunderstorms' : 'Severe turbulence', text: `${where}, ${[height, time].filter(Boolean).join(', ')}` };
}

/** "4 more waypoints before top of descent": no list of three passes for the whole way. */
function moreLine(s: SectorWeather): string | null {
  if (s.more === 0) return null;
  const named = s.winds.length > 1;
  return `${s.more} ${named ? 'more ' : ''}waypoint${s.more === 1 ? '' : 's'} before ${gates[s.gate]}${named ? '' : ', no wind on the plan'}`;
}

/** What is said beside the warnings, or in their place. "None" only when all of them were read. */
function readLine(s: SectorWeather): string | null {
  if (s.read === 'none') return 'Warnings not read';
  if (s.read === 'over') return "Can't tell the warnings: those read are over";
  if (s.read === 'part') return 'Warnings not read in full';
  return s.warnings.length ? null : 'No thunderstorm or turbulence warnings on this stretch';
}

/** `sector` null: not placed on the planned route. `lost`: nobody sees that a warning has ended, so none is shown. */
export function sectorCard(here: Vital[], sector: SectorWeather | 'noPlan' | null, lost: boolean): SectorCardView {
  const rows = here.map(simRow);
  const say = (text: string): SectorLine => ({ icon: 'unknown', strong: null, text });
  if (sector === 'noPlan') return { until: null, rows, more: null, lines: [say('No plan, so only what the sim reads')], foot: null };
  if (!sector) return { until: null, rows, more: null, lines: [say("wayPoint can't place you on the planned route")], foot: null };
  const winds = sector.winds.map((w, i): SectorRow => {
    const row = { key: `plan${i}`, icon: 'waypoint', label: `Wind at ${tops[w.ident] ?? w.ident}`, source: null };
    return w.kt === null || w.fromDeg === null ? { ...row, value: '', state: 'unknown', flag: 'Not on the plan' }
      : { ...row, value: w.kt < 0.5 ? 'Calm' : windText(w.fromDeg, w.kt), state: 'plan', flag: 'plan' };
  });
  const read = readLine(sector);
  return {
    until: `Until ${gates[sector.gate]}`, rows: [...rows, ...winds], more: moreLine(sector),
    lines: [
      ...(lost ? [say("Can't tell the warnings now")] : [...sector.warnings.map(warningLine), ...(read ? [{ ...say(read), ...(sector.read === 'whole' && { icon: 'info' }) }] : [])]),
    ],
    foot: sector.readAt && !lost ? `Real-world warnings, read ${formatTime(sector.readAt)}` : null,
  };
}
