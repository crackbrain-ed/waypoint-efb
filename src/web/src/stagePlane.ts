import type { StageId } from './state.ts';
import { resolveKnown, type Types } from './wallpaperAircraft.ts';

// The booked aircraft's shape for a flight's stages: which drawing, how large, how it is held. The code of the type picks a
// shipped drawing and goes nowhere else. Example type in comments: XTWN.

/** The side view for a booked type, its length in pixels and its scale in pixels per drawing unit; null for no type, or one nobody knows. */
export function stagePlane(code: string | null, types: Types): { file: string; length: number; scale: number } | null {
  const aircraft = resolveKnown(code, types);
  if (!aircraft) return null;
  // 34 px for a 40 m aircraft, other lengths damped as on the wallpapers. A unit is 0.1 m.
  const length = 34 * Math.sqrt(aircraft.length / 40);
  return { file: aircraft.side.file, length, scale: length / (aircraft.length * 10) };
}

/** Nose up in degrees: fixed per stage, never the sim's. */
export function pitchFor(stage: StageId | null, grounded: boolean): number {
  if (grounded) return 0;
  return stage === 'climb' ? 8 : stage === 'descent' ? -3 : 0;
}

export const gearDown = (stage: StageId | null, grounded: boolean): boolean => grounded || stage === 'approach';

/** The inside of a shipped drawing, with its gear or without, and its lowest point in drawing units. Seen a little from
 *  below, the near engine of some hangs under the wheels, by half a pixel at most in the strip. */
export function shapeOf(drawing: string, gear: boolean): { markup: string; lowest: number } {
  const body = drawing.replace(/^[\s\S]*?<svg[^>]*>/, '').replace(/<\/svg>\s*$/, '');
  const markup = gear ? body.replace('<g id="gear" display="none">', '<g>') : body.replace(/<g id="gear"[\s\S]*?<\/g>/, '');
  return { markup, lowest: Math.max(...Array.from(markup.matchAll(/[ML]-?[\d.]+ (-?[\d.]+)/g), (m) => Number(m[1]))) };
}

/** Where the shape stands from its place on the line: its wheels on the ground, or its origin on the flown line. */
export function stand(scale: number, lowest: number, pitch: number, grounded: boolean): string {
  const n = (v: number) => +v.toFixed(4);
  return `translate(0 ${grounded ? n(-lowest * scale) : 0}) rotate(${-pitch}) scale(${n(scale)})`;
}
