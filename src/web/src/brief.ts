// The flight in words before and after it: the lines come from the core whole, the page only dresses them. Pure.
import type { AlsoRow } from './flightScreen.ts';
import type { PcPage } from './onThePc.ts';
import type { Brief, BriefLine, Snapshot, WarningAhead } from './state.ts';

const titles: Record<Brief['kind'], string> = { flight: 'Flight brief', arrival: 'Arrival brief', summary: 'Flight summary' };
const icons: Record<string, string> = {
  departure: 'takeoff', cruise: 'wind', warnings: 'turbulence', arrival: 'cloud', runway: 'wind', crosswind: 'wind', planned: 'runway', fuel: 'fuel', alternate: 'alternate',
  landing: 'landing', stable: 'speed', turbulence: 'turbulence', storms: 'storm', times: 'clock', checks: 'clipboard', planStatus: 'route',
};

/** Its icon: a line about thunderstorms has theirs, whatever else it tells. */
export const lineIcon = (line: BriefLine): string =>
  (line.warn && (line.id === 'arrival' || /^thunderstorms/i.test(line.strong ?? '')) ? 'storm' : icons[line.id] ?? 'unknown');

export interface BriefBoxView { title: string; lines: BriefLine[] | null; rows: AlsoRow[]; foot: string | null; ofp: string | null; ofpPage?: PcPage }

/** What doesn't match stands first, in its own words: with the lines the figures that said it are gone. */
const amiss = (also: AlsoRow[]): BriefLine[] => also.flatMap((r) => {
  const said = r.key === 'planStatus' ? r.value : r.key === 'checks' ? r.note : null;
  return typeof said === 'string' && said ? [{ id: r.key, text: `${said[0].toUpperCase()}${said.slice(1).replace(/\.$/, '')}.`, before: null, strong: null, warn: false }] : [];
});

/** The box in the place of "Also": lines, or the same as figures where the pilot chose those. Null where the stage has no brief. */
export function briefBox(s: Snapshot, also: AlsoRow[]): BriefBoxView | null {
  const brief = s.flight?.brief;
  if (!brief) return null;
  const arrival = brief.kind === 'arrival';
  const told = brief.rows.map((r, i): AlsoRow => ({
    key: `${r.id}${i}`, icon: r.warn && r.id !== 'turbulence' && r.id !== 'unread' ? 'storm' : icons[r.id] ?? 'unknown', label: r.name, value: r.value, state: r.plan ? 'plan' : undefined, warn: r.warn,
  }));
  // At the stand and once parked the page's own figures, then what they don't hold.
  const rows = arrival ? told : [...also, ...told];
  const figures = !!s.setup.briefFigures && rows.length > 0;
  return {
    title: titles[brief.kind], lines: figures ? null : brief.kind === 'flight' ? [...amiss(also), ...brief.lines] : brief.lines, rows: figures ? rows : [],
    // The stand's and the parked figures are the sim's and the plan's: alone, the lines' sources are not theirs.
    foot: figures && !told.length ? null : brief.foot, ofp: brief.kind === 'flight' ? s.flight?.plan?.ofp ?? null : null,
    ...(__TABLET__ ? { ofpPage: ['ofp', s.flight!.id] as PcPage } : {}),
  };
}

/** The one line beside "Cruise". In steps of five minutes: it is not to change under the pilot's eyes. */
export function warningSay(w: WarningAhead, groundSpeedKt: number | null): string {
  const what = w.kind === 'storms' ? 'Thunderstorms' : 'Severe turbulence';
  const near = w.near ? ` near ${w.near}` : '';
  if (w.fromNm <= 0) return `${what} warned here${near}.`;
  const minutes = groundSpeedKt !== null && groundSpeedKt >= 100 ? Math.max(5, Math.round((w.fromNm / groundSpeedKt) * 12) * 5) : null;
  return `${what}${near || ' ahead'}${minutes === null ? '' : ` in about ${minutes} min`}.`;
}
