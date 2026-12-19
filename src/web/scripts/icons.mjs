// Draws wayPoint's home-screen icons: the diamond with a ring at its centre (the `waypoint` sprite of design-system/icons.js,
// `M12 2 22 12 12 22 2 12Z` and a circle of radius 3) in the program icon's blue on the app's dark background.
// No dependency: a supersampled raster, then a PNG written with zlib and its own CRC. Running it twice gives the same bytes.
//   node scripts/icons.mjs
import { deflateSync } from 'node:zlib';
import { mkdirSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const BACKGROUND = [0x0a, 0x0b, 0x0d];
// The blue of wayPoint.ico.
const INK = [0x18, 0x73, 0xc3];
const SAMPLES = 4;

const crcTable = Array.from({ length: 256 }, (_, n) => {
  let c = n;
  for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
  return c >>> 0;
});
const crc32 = (bytes) => {
  let c = 0xffffffff;
  for (const b of bytes) c = crcTable[(c ^ b) & 0xff] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
};
const chunk = (type, data) => {
  const body = Buffer.concat([Buffer.from(type, 'ascii'), data]);
  const out = Buffer.alloc(8 + data.length + 4);
  out.writeUInt32BE(data.length, 0);
  body.copy(out, 4);
  out.writeUInt32BE(crc32(body), 8 + data.length);
  return out;
};

/** The diamond spans `fraction` of the width; the sprite's own units are 24 wide, the diamond 20. */
export function icon(size, fraction) {
  const k = (size * fraction) / 20;
  const centre = size / 2;
  const rows = [];
  for (let y = 0; y < size; y++) {
    const row = Buffer.alloc(1 + size * 3);
    for (let x = 0; x < size; x++) {
      let covered = 0;
      for (let sy = 0; sy < SAMPLES; sy++) {
        for (let sx = 0; sx < SAMPLES; sx++) {
          const dx = Math.abs(x + (sx + 0.5) / SAMPLES - centre) / k;
          const dy = Math.abs(y + (sy + 0.5) / SAMPLES - centre) / k;
          if (dx + dy <= 10 && dx * dx + dy * dy >= 9) covered++;
        }
      }
      const share = covered / (SAMPLES * SAMPLES);
      for (let c = 0; c < 3; c++) row[1 + x * 3 + c] = Math.round(BACKGROUND[c] + (INK[c] - BACKGROUND[c]) * share);
    }
    rows.push(row);
  }
  const header = Buffer.alloc(13);
  header.writeUInt32BE(size, 0);
  header.writeUInt32BE(size, 4);
  header.set([8, 2, 0, 0, 0], 8);
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk('IHDR', header), chunk('IDAT', deflateSync(Buffer.concat(rows), { level: 9 })), chunk('IEND', Buffer.alloc(0)),
  ]);
}

// "Maskable" icons are cropped to a circle or a squircle by the phone: the mark stays inside the central 60 %.
export const icons = [
  ['waypoint-192.png', 192, 0.8],
  ['waypoint-512.png', 512, 0.8],
  ['waypoint-maskable-512.png', 512, 0.6],
  ['apple-touch-icon.png', 180, 0.8],
];

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const folder = fileURLToPath(new URL('../public/icons/', import.meta.url));
  mkdirSync(folder, { recursive: true });
  for (const [name, size, fraction] of icons) writeFileSync(folder + name, icon(size, fraction));
}
