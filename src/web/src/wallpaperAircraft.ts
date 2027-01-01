import type { Snapshot, StageId, Wallpaper } from './state.ts';
import { hasPlan } from './viewModel.ts';

// The page's port of design-system/wallpapers/aircraft/compose.mjs: the same steps, so the same text comes out.
// Example type in comments: XTWN.

export type Phase = 'climb' | 'cruise' | 'approach';

/** An entry of design-system/wallpapers/slots.json. */
export interface Slot {
  x: number; y: number; scale: number; view: 'side' | 'plan'; heading: number; phase: Phase; pitch: number; path: number; contrail: number; colour: string; trail?: string;
}
export interface View { file: string; below?: number; exhaust: [number, number][] }
/** An entry of design-system/wallpapers/aircraft/types.json. */
export interface Drawing { name: string; class: string; length: number; contrail: boolean; side: View; plan: View }
export interface Types { aircraft: Record<string, Drawing>; icao: Record<string, string>; families: [string, string][]; fallback: string }

const n = (v: number) => +v.toFixed(1);

/** Pitch and flight-path angle in degrees for a phase the slot was not drawn for. */
export const PHASES: Record<Phase, { pitch: number; path: number }> = {
  climb: { pitch: 10, path: 6 }, cruise: { pitch: 2.5, path: 0 }, approach: { pitch: 3, path: -3 },
};

/** The drawing for an ICAO type code: the type itself, a close relative, or the generic of its family; the fallback for any other. */
export function resolve(code: string | null | undefined, types: Types): { id: string } & Drawing {
  return resolveKnown(code, types) ?? { id: types.fallback, ...types.aircraft[types.fallback] };
}

/** The same without the fallback: null for a code nobody knows. The code is only looked up, and never among a table's own inherited names. */
export function resolveKnown(code: string | null | undefined, types: Types): { id: string } & Drawing | null {
  const c = String(code ?? '').toUpperCase();
  const id = Object.hasOwn(types.icao, c) ? types.icao[c] : types.families.find(([re]) => new RegExp(re).test(c))?.[1];
  return id === undefined ? null : { id, ...types.aircraft[id] };
}

/** A drawing as long as the type's own, with nothing in it: the line draws the plain plane for it, or nothing where it has an outline of one point. */
export function roomOf(aircraft: Drawing, empty: boolean): string {
  // The drawings are in units of 0.1 m, with 4 units beside them on each side.
  return `<svg viewBox="0 0 ${aircraft.length * 10 + 8} 1">${empty ? '<path d="M0 0"/>' : ''}</svg>`;
}

/** scene: the wallpaper SVG text. slot: its entry in slots.json. aircraft: an entry of types.json. drawing: that aircraft's SVG text for slot.view. */
export function place({ scene, slot, aircraft, drawing, phase = slot.phase }: { scene: string; slot: Slot; aircraft: Drawing; drawing: string; phase?: Phase }): string {
  const att = phase === slot.phase ? slot : PHASES[phase];
  const side = slot.view !== 'plan';
  const view = aircraft[side ? 'side' : 'plan'];
  const s = slot.scale * Math.sqrt(40 / aircraft.length) / 10;
  const flip = side && slot.heading > 180 ? -1 : 1;
  const turn = side ? -att.pitch : slot.heading - 90;
  const a = turn * Math.PI / 180;
  const at = ([x, y]: [number, number]) => [slot.x + flip * s * (x * Math.cos(a) - y * Math.sin(a)), slot.y + s * (x * Math.sin(a) + y * Math.cos(a))];
  let body = drawing.replace(/^[\s\S]*?<svg[^>]*>/, '').replace(/<\/svg>\s*$/, '');
  body = phase === 'approach' && side ? body.replace(' display="none"', '') : body.replace(/<g id="gear"[\s\S]*?<\/g>/, '');
  let layer = '';
  if (slot.contrail && phase !== 'approach' && aircraft.contrail) {
    const g = side ? att.path * Math.PI / 180 : -a;
    const d = side ? [-flip * Math.cos(g), Math.sin(g)] : [-Math.cos(a), -Math.sin(a)];
    const gap = aircraft.length * 5 * s;
    const w = n(Math.max(1.6, 26 * s));
    const c = slot.trail ?? '#ffffff';
    const ends = view.exhaust.map((e) => {
      const [x, y] = at(e);
      return [x + d[0] * gap, y + d[1] * gap, x + d[0] * (gap + slot.contrail), y + d[1] * (gap + slot.contrail)].map(n);
    });
    const m = ends[0];
    const pad = 40;
    const bx = [
      Math.min(...ends.flatMap((e) => [e[0], e[2]])) - pad, Math.min(...ends.flatMap((e) => [e[1], e[3]])) - pad,
      Math.max(...ends.flatMap((e) => [e[0], e[2]])) + pad, Math.max(...ends.flatMap((e) => [e[1], e[3]])) + pad,
    ].map(n);
    layer += `<linearGradient id="wl-trail" gradientUnits="userSpaceOnUse" x1="${m[0]}" y1="${m[1]}" x2="${m[2]}" y2="${m[3]}"><stop offset="0" stop-color="${c}" stop-opacity="0"/><stop offset=".12" stop-color="${c}" stop-opacity=".6"/><stop offset=".5" stop-color="${c}" stop-opacity=".25"/><stop offset="1" stop-color="${c}" stop-opacity="0"/></linearGradient><filter id="wl-soft" filterUnits="userSpaceOnUse" x="${bx[0]}" y="${bx[1]}" width="${n(bx[2] - bx[0])}" height="${n(bx[3] - bx[1])}"><feGaussianBlur stdDeviation="${n(Math.max(1.2, 9 * s))}"/></filter>` +
      `<g filter="url(#wl-soft)" stroke="url(#wl-trail)" stroke-width="${w}" stroke-linecap="round" fill="none">${ends.map((e) => `<path d="M${e[0]} ${e[1]}L${e[2]} ${e[3]}"/>`).join('')}</g>`;
  }
  layer += `<g transform="translate(${slot.x} ${slot.y})${flip < 0 ? ' scale(-1 1)' : ''} rotate(${n(turn)}) scale(${+s.toFixed(4)})" fill="${slot.colour}">${body.trim()}</g>`;
  layer = `<g id="aircraft">${layer}</g>`;
  return scene.includes('<!--aircraft-->') ? scene.replace('<!--aircraft-->', layer) : scene.replace(/<\/svg>\s*$/, layer + '</svg>\n');
}

/** The attitude for the stage; undefined is the slot's own (on the ground, or no stage). Descent keeps the cruise attitude. */
export function phaseFor(stage: StageId | null | undefined): Phase | undefined {
  switch (stage) {
    case 'climb': return 'climb';
    case 'cruise': case 'descent': return 'cruise';
    case 'approach': return 'approach';
    default: return undefined;
  }
}

/** The type of the booking or plan: never the sim's. Null for a flight with no plan, one that is closed, or no type. */
export function bookedType(flight: Snapshot['flight']): string | null {
  return flight?.closed ? null : flownType(flight);
}

/** The same for the flight's own page, which stands after the flight was closed too. */
export function flownType(flight: Snapshot['flight']): string | null {
  if (!flight || !hasPlan(flight.start?.scenario)) return null;
  const type = flight.values?.aircraftType;
  const own = type && (type.source === 'pilot' || type.source === 'plan' || type.source === 'booking') ? type.value : null;
  const code = (own ?? flight.plan?.aircraftIcao ?? '').trim();
  return code === '' ? null : code;
}

/** What to draw into the scene shown: null on an own picture, with the setting off, locked, or without a booked type. */
export function aircraftFor(shown: Wallpaper | undefined, snapshot: Snapshot | null, locked: boolean): { code: string; phase: Phase | undefined } | null {
  if (!shown || shown.own || !shown.showAircraft || locked || !snapshot) return null;
  const code = bookedType(snapshot.flight);
  return code === null ? null : { code, phase: phaseFor(snapshot.stage.id) };
}

export const sceneDataUrl = (svg: string) => 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(svg);
