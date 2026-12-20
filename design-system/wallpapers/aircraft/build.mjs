// Writes the aircraft layer from models.mjs: <type>.svg (side), <type>-plan.svg (from below) and types.json.
// Usage: node build.mjs   (run in this folder, or from anywhere)
import { writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { MODELS, project } from './models.mjs';
const here = fileURLToPath(new URL('.', import.meta.url));
// The side view is taken from abeam and a little below, as an aircraft in the sky is seen: enough for the wing and the far
// engine to show. Four-engine types need less; high-wing turboprops are clearest from exactly abeam.
const BELOW = { narrowbody: 12, widebody: 12, regional: 12, quad: 8, turboprop: 0 };
const svg = p => { const [x0, y0, x1, y1] = p.box, m = 4; return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="${x0 - m} ${y0 - m} ${+(x1 - x0 + 2 * m).toFixed(1)} ${+(y1 - y0 + 2 * m).toFixed(1)}" fill="currentColor"><path d="${p.main}"/>${p.faint ? `<path opacity=".35" d="${p.faint}"/>` : ''}${p.gear ? `<g id="gear" display="none"><path d="${p.gear}"/></g>` : ''}</svg>\n`; };
const aircraft = {};
for (const [id, m] of Object.entries(MODELS)) { const below = BELOW[m.cls], side = project(m, below), plan = project({ ...m, parts: m.parts.filter(q => !q.gear) }, 90);
  writeFileSync(`${here}${id}.svg`, svg(side)); writeFileSync(`${here}${id}-plan.svg`, svg(plan));
  aircraft[id] = { name: m.name, class: m.cls, length: m.L, contrail: m.contrail !== false, side: { file: `${id}.svg`, below, exhaust: side.exhaust }, plan: { file: `${id}-plan.svg`, exhaust: plan.exhaust } }; }
// ICAO type designators to a drawing. Close relatives share the nearest one.
const icao = {}; for (const [id, codes] of Object.entries({
  a319: 'A318 A319 A19N', a320: 'A320', a20n: 'A20N', a21n: 'A321 A21N', b738: 'B736 B737 B738 B739', b38m: 'B37M B38M B39M B3XM', b752: 'B752 B753', b763: 'B762 B763 B764',
  a333: 'A332 A333 A338 A339', a359: 'A359 A35K', b789: 'B788 B789 B78X', b77w: 'B772 B77L B773 B77W', b744: 'B744 B74S', b748: 'B748', a388: 'A388',
  e190: 'E170 E75L E75S E190 E290', e195: 'E195 E295', crj9: 'CRJ1 CRJ2 CRJ7 CRJ9 CRJX CR9', at76: 'AT43 AT45 AT46 AT72 AT73 AT75 AT76', dh8d: 'DH8A DH8B DH8C DH8D' })) for (const c of codes.split(' ')) icao[c] = id;
// Any other code: the first family whose pattern matches, else the fallback.
const families = [
  ['^(AT[4-7]|DH8|DHC|SF34|SB20|JS[34]|B190|BE|C208|PC12|F27|F50|E120|L410|AN2|AN3|D228|D328|SW4|C130|A400)', 'generic-turboprop'],
  ['^(CRJ|E13|E14|E45|F70|F100|F28|B71|MD8|MD9|DC9|J328|T134|T154|GL|CL|C5|C6|C7|FA|LJ|E50|E55|H25)', 'generic-regional'],
  ['^(A34|A38|B74|IL86|IL96|A124|A225|B70|DC8|VC10)', 'generic-quad'],
  ['^(A30|A31|A33|A35|B76|B77|B78|DC10|MD11|L101)', 'generic-widebody'],
  ['^(B73|B72|BCS|C919|MC2|T204)', 'generic-narrowbody']];
writeFileSync(`${here}types.json`, JSON.stringify({ units: 'drawings are in units of 0.1 m, nose to the right, origin at mid-length on the fuselage centreline', aircraft, icao, families, fallback: 'generic-narrowbody' }, null, 1).replace(/\n\s+(?=[^{}]*\})/g, ' ').replace(/\[\s+([-\d.]+),\s+([-\d.]+)\s+\]/g, '[$1, $2]') + '\n');
console.log(Object.keys(aircraft).length + ' aircraft');
