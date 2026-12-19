// Puts the booked aircraft into a wallpaper. Plain string work, so the same steps port to C# or TypeScript as they are.
//   compose('summer-coast', 'B789')            -> the scene's SVG with a 787-9 in its slot, in the slot's own phase
//   compose('summer-coast', 'B789', 'cruise')  -> the same, level, on the cruise attitude
// place({ scene, slot, aircraft, drawing, phase }) is the same without touching the disk.
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
const here = fileURLToPath(new URL('.', import.meta.url)), read = f => readFileSync(here + f, 'utf8'), n = v => +v.toFixed(1);

// Pitch and flight-path angle in degrees for a phase the slot was not drawn for. The nose is always above the path.
export const PHASES = { climb: { pitch: 10, path: 6 }, cruise: { pitch: 2.5, path: 0 }, approach: { pitch: 3, path: -3 } };

/** The drawing for an ICAO type code: the type itself, a close relative, or the generic of its family. */
export function resolve(code, types) {
  const c = String(code ?? '').toUpperCase(), id = types.icao[c] ?? types.families.find(([re]) => new RegExp(re).test(c))?.[1] ?? types.fallback;
  return { id, ...types.aircraft[id] };
}

/** scene: the wallpaper SVG text. slot: its entry in slots.json. aircraft: an entry of types.json. drawing: that aircraft's SVG text for slot.view. */
export function place({ scene, slot, aircraft, drawing, phase = slot.phase }) {
  const att = phase === slot.phase ? slot : PHASES[phase], side = slot.view !== 'plan', view = aircraft[side ? 'side' : 'plan'];
  // Larger types are drawn larger, but damped, so that a widebody still sits quietly in the slot.
  const s = slot.scale * Math.sqrt(40 / aircraft.length) / 10;
  // Side view: the nose points right (heading 90) or left (270) and is raised by the pitch. Planform: turned to the heading.
  const flip = side && slot.heading > 180 ? -1 : 1, turn = side ? -att.pitch : slot.heading - 90, a = turn * Math.PI / 180;
  const at = ([x, y]) => [slot.x + flip * s * (x * Math.cos(a) - y * Math.sin(a)), slot.y + s * (x * Math.sin(a) + y * Math.cos(a))];
  let body = drawing.replace(/^[\s\S]*?<svg[^>]*>/, '').replace(/<\/svg>\s*$/, '');
  body = phase === 'approach' && side ? body.replace(' display="none"', '') : body.replace(/<g id="gear"[\s\S]*?<\/g>/, '');
  let layer = '';
  // A contrail only where the scene has the height for one, never on approach, never behind a turboprop. It starts half a
  // length behind the engines and lies along the flight path, which in a climb is flatter than the fuselage.
  if (slot.contrail && phase !== 'approach' && aircraft.contrail) {
    const g = side ? att.path * Math.PI / 180 : -a, d = side ? [-flip * Math.cos(g), Math.sin(g)] : [-Math.cos(a), -Math.sin(a)], gap = aircraft.length * 5 * s, w = n(Math.max(1.6, 26 * s)), c = slot.trail ?? '#ffffff';
    const ends = view.exhaust.map(e => { const [x, y] = at(e); return [x + d[0] * gap, y + d[1] * gap, x + d[0] * (gap + slot.contrail), y + d[1] * (gap + slot.contrail)].map(n); }), m = ends[0], pad = 40, bx = [Math.min(...ends.flatMap(e => [e[0], e[2]])) - pad, Math.min(...ends.flatMap(e => [e[1], e[3]])) - pad, Math.max(...ends.flatMap(e => [e[0], e[2]])) + pad, Math.max(...ends.flatMap(e => [e[1], e[3]])) + pad].map(n);
    layer += `<linearGradient id="wp-trail" gradientUnits="userSpaceOnUse" x1="${m[0]}" y1="${m[1]}" x2="${m[2]}" y2="${m[3]}"><stop offset="0" stop-color="${c}" stop-opacity="0"/><stop offset=".12" stop-color="${c}" stop-opacity=".6"/><stop offset=".5" stop-color="${c}" stop-opacity=".25"/><stop offset="1" stop-color="${c}" stop-opacity="0"/></linearGradient><filter id="wp-soft" filterUnits="userSpaceOnUse" x="${bx[0]}" y="${bx[1]}" width="${n(bx[2] - bx[0])}" height="${n(bx[3] - bx[1])}"><feGaussianBlur stdDeviation="${n(Math.max(1.2, 9 * s))}"/></filter>` +
      `<g filter="url(#wp-soft)" stroke="url(#wp-trail)" stroke-width="${w}" stroke-linecap="round" fill="none">${ends.map(e => `<path d="M${e[0]} ${e[1]}L${e[2]} ${e[3]}"/>`).join('')}</g>`;
  }
  layer += `<g transform="translate(${slot.x} ${slot.y})${flip < 0 ? ' scale(-1 1)' : ''} rotate(${n(turn)}) scale(${+s.toFixed(4)})" fill="${slot.colour}">${body.trim()}</g>`;
  layer = `<g id="aircraft">${layer}</g>`;
  return scene.includes('<!--aircraft-->') ? scene.replace('<!--aircraft-->', layer) : scene.replace(/<\/svg>\s*$/, layer + '</svg>\n');
}

/** scene: a wallpaper name, e.g. 'summer-coast'. code: an ICAO type code, e.g. 'A20N'. phase: climb, cruise or approach; left out, the slot's own. */
export function compose(scene, code, phase) {
  const types = JSON.parse(read('types.json')), slot = JSON.parse(read('../slots.json'))[scene], aircraft = resolve(code, types);
  return place({ scene: read(`../${scene}.svg`), slot, aircraft, drawing: read(aircraft[slot.view === 'plan' ? 'plan' : 'side'].file), phase });
}
