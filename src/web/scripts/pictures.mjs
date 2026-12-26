// Pictures for the gallery run, with nothing but Node: reads and writes PNG, compares two pictures, and keeps to one folder.
import { resolve, sep } from 'node:path';
import { crc32, deflateSync, inflateSync } from 'node:zlib';

const SIGNATURE = Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]);

/** The guess of the Paeth filter: which of the three neighbours is nearest. */
const paeth = (a, b, c) => { const p = a + b - c, x = Math.abs(p - a), y = Math.abs(p - b), z = Math.abs(p - c); return x <= y && x <= z ? a : y <= z ? b : c; };

/** A PNG as Edge or encode() writes it (8 bits, not interlaced): width, height and four bytes for each pixel. */
export function decode(png) {
  if (!png.subarray(0, 8).equals(SIGNATURE)) throw new Error('not a PNG');
  let head, palette;
  const packed = [];
  for (let at = 8; at < png.length;) {
    const length = png.readUInt32BE(at), type = png.toString('latin1', at + 4, at + 8), body = png.subarray(at + 8, at + 8 + length);
    if (type === 'IHDR') head = body;
    if (type === 'PLTE') palette = body;
    if (type === 'IDAT') packed.push(body);
    at += length + 12;
  }
  const width = head.readUInt32BE(0), height = head.readUInt32BE(4), parts = { 2: 3, 3: 1, 6: 4 }[head[9]];
  if (head[8] !== 8 || !parts || head[12]) throw new Error('a kind of PNG this run does not make');
  const raw = inflateSync(Buffer.concat(packed)), wide = width * parts, lines = Buffer.alloc(wide * height), data = Buffer.alloc(width * height * 4);
  for (let y = 0; y < height; y++) {
    const filter = raw[y * (wide + 1)], from = y * (wide + 1) + 1, to = y * wide;
    if (!filter) { raw.copy(lines, to, from, from + wide); continue; }
    for (let x = 0; x < wide; x++) {
      const a = x < parts ? 0 : lines[to + x - parts], b = y ? lines[to + x - wide] : 0;
      lines[to + x] = raw[from + x] + (filter === 1 ? a : filter === 2 ? b : filter === 3 ? (a + b) >> 1 : paeth(a, b, x < parts || !y ? 0 : lines[to + x - wide - parts]));
    }
  }
  if (parts === 4) return { width, height, data: lines };
  for (let i = 0, at = 0; i < data.length; i += 4, at += parts) {
    const [bytes, k] = parts === 1 ? [palette, lines[at] * 3] : [lines, at];
    data[i] = bytes[k]; data[i + 1] = bytes[k + 1]; data[i + 2] = bytes[k + 2]; data[i + 3] = 255;
  }
  return { width, height, data };
}

const chunk = (type, body) => {
  const out = Buffer.alloc(body.length + 12);
  out.writeUInt32BE(body.length);
  out.write(type, 4, 'latin1');
  body.copy(out, 8);
  out.writeUInt32BE(crc32(out.subarray(4, body.length + 8)), body.length + 8);
  return out;
};

/**
 * At most 256 colours for a picture of flat grounds and letters: the most used stay as they are, the shades at the edges of
 * letters are rounded by at most 4 of 255. That makes the file a third as large. Null for a picture with more, as a sky.
 */
function fewColours({ width, height, data }) {
  const used = new Map(), size = width * height;
  for (let i = 0; i < size; i++) { const c = data.readUInt32BE(i * 4) >>> 8; used.set(c, (used.get(c) ?? 0) + 1); }
  const often = new Set(used.size <= 256 ? used.keys() : [...used].sort((a, b) => b[1] - a[1]).slice(0, 48).map(([c]) => c));
  for (const step of [4, 8]) {
    const near = (part) => Math.min(255, Math.round(part / step) * step), table = [], place = new Map(), at = new Map();
    for (const c of used.keys()) {
      const to = often.has(c) ? c : (near(c >> 16) << 16) | (near((c >> 8) & 255) << 8) | near(c & 255);
      if (!place.has(to)) { place.set(to, table.length); table.push(to); }
      at.set(c, place.get(to));
    }
    if (table.length <= 256) return { table, at };
  }
  return null;
}

/** A sky has too many colours for a table, which would round them further than its grain allows, and that grain makes a large file: a pixel takes the kept colour above or left of it where that is at most 2 of 255 off. */
function withoutGrain({ width, height, data }) {
  const out = Buffer.from(data);
  for (let y = 0; y < height; y++) for (let x = 0; x < width; x++) {
    const at = (y * width + x) * 4;
    for (const by of [y ? at - width * 4 : -1, x ? at - 4 : -1]) if (by >= 0 && [0, 1, 2].every((c) => Math.abs(out[by + c] - data[at + c]) <= 2)) { out.copy(out, at, by, by + 3); break; }
  }
  return out;
}

/** The PNG that is kept: small, and as the picture was but for the rounding above. `sky`: also without the grain of a sky. */
export function encode(picture, sky = false) {
  const { width, height } = picture, few = sky ? null : fewColours(picture), data = sky ? withoutGrain(picture) : picture.data, head = Buffer.alloc(13);
  head.writeUInt32BE(width);
  head.writeUInt32BE(height, 4);
  head.set([8, few ? 3 : 2, 0, 0, 0], 8);
  const wide = width * (few ? 1 : 3), lines = Buffer.alloc(height * (wide + 1));
  const at = (x, y) => (x < 0 || y < 0 ? 0 : data[(y * width + Math.floor(x / 3)) * 4 + (x % 3)]);
  for (let y = 0; y < height; y++) {
    const to = y * (wide + 1) + 1;
    if (few) for (let x = 0; x < wide; x++) lines[to + x] = few.at.get(data.readUInt32BE((y * width + x) * 4) >>> 8);
    else {
      lines[to - 1] = 4;
      for (let x = 0; x < wide; x++) lines[to + x] = at(x, y) - paeth(at(x - 3, y), at(x, y - 1), y && x >= 3 ? at(x - 3, y - 1) : 0);
    }
  }
  const table = few ? [chunk('PLTE', Buffer.from(few.table.flatMap((c) => [c >> 16, (c >> 8) & 255, c & 255])))] : [];
  return Buffer.concat([SIGNATURE, chunk('IHDR', head), ...table, chunk('IDAT', deflateSync(lines, { level: 9 })), chunk('IEND', Buffer.alloc(0))]);
}

/** The moment, in ms, at which a picture stops what repeats: the middle of a step of all of it (steps of 33.3 and 100 ms). Where a step changes, a billionth of a millisecond gives another picture. */
export const STOPPED_AT = 450;
/**
 * In the page: ends what moves once and stops what repeats at that moment. Gives how many moved. A stopped movement keeps a layer of its own, whose soft
 * edges depend on when the browser drew it; so its moment is written into the style and the movement taken away. The next call gives it back first.
 */
export const STAND = `(() => {
  const moved = document.getAnimations().filter((a) => a.playState === 'running').length;
  for (const [a, el, transform, opacity] of (window.stoodStill ?? []).reverse()) {
    Object.assign(el.style, { transform, opacity });
    if (el.isConnected && getComputedStyle(el).animationName.split(', ').includes(a.animationName)) a.play();
  }
  window.stoodStill = [];
  // What a scene itself has stopped stays as it is.
  for (const a of document.getAnimations().filter((a) => a.playState === 'running')) {
    if (a.effect.getComputedTiming().endTime !== Infinity) { a.finish(); continue; }
    a.pause();
    a.currentTime = ${STOPPED_AT};
    if (!a.effect.pseudoElement) window.stoodStill.push([a, a.effect.target, a.effect.target.style.transform, a.effect.target.style.opacity]);
  }
  // A part that is not drawn has no style to write.
  window.stoodStill = window.stoodStill.filter(([a]) => { try { a.commitStyles(); return true; } catch { return false; } });
  for (const [a] of window.stoodStill) a.cancel();
  return moved;
})()`;
/** A colour may be this far off, of 255: the rounding of a kept picture, and no more. */
export const STEP = 4;
/** So many pixels may be further off than that. A sign of 18 px that is gone is more. */
export const PIXELS = 12;

/** How many pixels of two pictures differ, and the new one faded with those in red. Null when they are the same picture. */
export function difference(kept, now) {
  if (kept.width !== now.width || kept.height !== now.height) return { pixels: Infinity, picture: now };
  if (kept.data.equals(now.data)) return null;
  const data = Buffer.alloc(now.data.length);
  let pixels = 0;
  for (let i = 0; i < data.length; i += 4) {
    const off = Math.max(Math.abs(kept.data[i] - now.data[i]), Math.abs(kept.data[i + 1] - now.data[i + 1]), Math.abs(kept.data[i + 2] - now.data[i + 2])) > STEP;
    if (off) pixels++;
    for (let c = 0; c < 3; c++) data[i + c] = off ? [255, 0, 0][c] : now.data[i + c] >> 2;
    data[i + 3] = 255;
  }
  return { pixels, picture: { width: now.width, height: now.height, data } };
}
export const differs = (kept, now) => (difference(kept, now)?.pixels ?? 0) > PIXELS;

/** Whether the picture of a view at a size as "390x844-dark" is kept: `kept` of a scene, for all of its views or by their names; a view that is not named keeps all, so that none is forgotten. */
export const isKept = (kept, view, size) => !kept || !(Array.isArray(kept) || kept[view]) || (Array.isArray(kept) ? kept : kept[view]).some((s) => size.startsWith(`${s.join('x')}-`));

/** What --update writes for this picture, or null where the kept file is that already. A change too small for the run is renewed too. A drawing whose colours fit a table is no sky, also where few of its sizes are kept. */
export function renewed(keptFile, now, sky = false) {
  const plain = encode(now), file = sky && plain[25] !== 3 ? encode(now, true) : plain;
  return keptFile?.equals(file) ? null : file;
}

/** The path of a file in a folder; an error for a name that leads out of it. */
export function inside(folder, ...names) {
  const path = resolve(folder, ...names);
  if (!path.startsWith(resolve(folder) + sep)) throw new Error(`${names.join('/')} is not in ${folder}`);
  return path;
}

/** The browser mixes two steps of a gradient as a fine grain of 8 by 8 pixels, so that no edge of a step is seen. */
const GRAIN = 8;
/** How a sky changes: `grain` is the largest jump of a colour from one pixel to the next, `band` the largest one between the means of two fields of the grain, which is what an eye sees. */
export function jumps({ width, height, data }) {
  let grain = 0, band = 0;
  const wide = Math.floor(width / GRAIN), high = Math.floor(height / GRAIN), means = new Float64Array(wide * high * 3);
  for (let y = 0; y < height; y++) for (let x = 0; x < width; x++) for (let c = 0, at = (y * width + x) * 4; c < 3; c++) {
    if (x) grain = Math.max(grain, Math.abs(data[at + c] - data[at + c - 4]));
    if (y) grain = Math.max(grain, Math.abs(data[at + c] - data[at + c - width * 4]));
    const fx = Math.floor(x / GRAIN), fy = Math.floor(y / GRAIN);
    if (fx < wide && fy < high) means[(fy * wide + fx) * 3 + c] += data[at + c] / GRAIN ** 2;
  }
  for (let i = 0; i < means.length; i++) {
    if (i % (wide * 3) >= 3) band = Math.max(band, Math.abs(means[i] - means[i - 3]));
    if (i >= wide * 3) band = Math.max(band, Math.abs(means[i] - means[i - wide * 3]));
  }
  return { grain, band };
}
/** Whether a sky shows bands: more than one step between two fields, or a grain coarser than the browser's own. */
export const banded = (picture) => { const { grain, band } = jumps(picture); return band > 1 || grain > 3; };
