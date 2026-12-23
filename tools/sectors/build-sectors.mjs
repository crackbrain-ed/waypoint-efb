// Builds wayPoint's file of sector outlines from two VATSIM community projects, both under CC BY-SA 4.0. What this
// writes is an adaptation of them and stays under that licence (THIRD-PARTY-NOTICES.md).
//
//   node tools/sectors/build-sectors.mjs <VATSpy.dat> <Boundaries.geojson> <TRACONBoundaries.geojson>
//        --vatspy v2612.1 --tracon v1.2.16 [--out <file.json.gz>]
//
// Download the files of one tagged release each first, and refresh them at each release of wayPoint:
// https://github.com/vatsimnetwork/vatspy-data-project/releases and
// https://github.com/vatsimnetwork/simaware-tracon-project/releases.
//
// Out: centres (firs) with the callsign prefixes that mean each, groups of them (uirs), approaches (tracons) and the
// short names of airports. An outline is a list of polygons, a polygon its rings (the first the outside), a ring its
// points one after another, longitude before latitude.
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { gzipSync } from 'node:zlib';

const round = (n) => Math.round(n * 1000) / 1000;

/** The rows of one part of VATSpy.dat: fields between bars, comments after a semicolon. */
function part(dat, name) {
  const lines = dat.split(/\r?\n/);
  const at = lines.indexOf(`[${name}]`);
  if (at < 0) throw new Error(`no [${name}] in VATSpy.dat`);
  const rest = lines.slice(at + 1);
  const end = rest.findIndex((l) => l.startsWith('['));
  return (end < 0 ? rest : rest.slice(0, end)).filter((l) => l.trim() && !l.startsWith(';')).map((l) => l.split('|').map((f) => f.trim()));
}

/** The outline without points that say nothing after rounding. A ring across the 180th meridian is left out. */
function outline(geometry) {
  const polygons = geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates;
  return polygons.map((polygon) => polygon.map((points) => {
    const ring = [];
    for (const [lon, lat] of points) {
      const [x, y] = [round(lon), round(lat)];
      if (ring.length === 0 || ring.at(-2) !== x || ring.at(-1) !== y) ring.push(x, y);
    }
    const lons = ring.filter((_, i) => i % 2 === 0);
    return ring.length >= 6 && Math.max(...lons) - Math.min(...lons) <= 180 ? ring : null;
  })).filter((polygon) => polygon[0]).map((polygon) => polygon.filter(Boolean));
}

/** "Langen Radar (North) - Langen" says its centre twice; no text of wayPoint has a dash. */
export function plainName(name) {
  const [first, ...rest] = name.split(/\s+[-–—]\s+/);
  return /ACC|TMA|Radar|Control/.test(first) || rest.every((r) => first.includes(r)) ? first : [first, ...rest].join(', ');
}

export function build(dat, boundaries, tracon, versions) {
  const shapes = new Map();
  for (const f of boundaries.features) {
    const held = shapes.get(f.properties.id) ?? { land: [], ocean: [] };
    held[f.properties.oceanic === '1' ? 'ocean' : 'land'].push(...outline(f.geometry));
    shapes.set(f.properties.id, held);
  }
  const firs = new Map();
  for (const [id, name, prefix, boundary] of part(dat, 'FIRs')) {
    const shape = shapes.get(boundary);
    if (!shape) continue;
    // Where a centre has an oceanic outline beside its own, that one is its FSS position's.
    const both = shape.land.length > 0 && shape.ocean.length > 0;
    const put = (key, suffix, polygons) => {
      if (polygons.length === 0) return;
      const fir = firs.get(key) ?? { id, suffix, as: [], polygons };
      const called = (prefix || id).toUpperCase();
      if (fir.as.every(([p]) => p !== called)) fir.as.push([called, plainName(name)]);
      firs.set(key, fir);
    };
    put(id, undefined, both ? shape.land : [...shape.land, ...shape.ocean]);
    if (both) put(`${id}/FSS`, 'FSS', shape.ocean);
  }
  const uirs = part(dat, 'UIRs').map(([prefix, name, of]) => ({
    prefix: prefix.toUpperCase(), name: plainName(name), firs: (of ?? '').split(',').filter((id) => firs.has(id)),
  })).filter((u) => u.firs.length > 0);
  // Centres and towers are placed by the other file and by their airport.
  const tracons = tracon.features.filter((f) => !/(TWR|CTR)$/.test(f.properties.suffix ?? '')).map((f) => {
    const parts = (f.properties.suffix ?? '').split('_').filter(Boolean);
    const suffix = parts.pop();
    const prefixes = [f.properties.prefix].flat().map((p) => [p, ...parts].join('_').toUpperCase());
    return { id: f.properties.id, name: plainName(f.properties.name), prefixes, suffix, polygons: outline(f.geometry) };
  }).filter((t) => t.polygons.length > 0);
  const aliases = new Map();
  const airports = part(dat, 'Airports').filter((a) => a[4] && a[4] !== a[0]);
  // The airport itself before its other entries.
  for (const [icao, , , , alias] of [...airports.filter((a) => a[6] !== '1'), ...airports.filter((a) => a[6] === '1')])
    if (!aliases.has(alias.toUpperCase())) aliases.set(alias.toUpperCase(), icao.toUpperCase());
  return { versions, firs: [...firs.values()], uirs, tracons, airports: Object.fromEntries(aliases) };
}

const main = process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url);
if (main) {
  const args = process.argv.slice(2);
  const opt = (n) => { const i = args.indexOf(`--${n}`); return i >= 0 ? args[i + 1] : undefined; };
  const files = args.filter((a, i) => !a.startsWith('--') && !args[i - 1]?.startsWith('--'));
  const versions = { vatspy: opt('vatspy'), tracon: opt('tracon') };
  if (files.length !== 3 || !versions.vatspy || !versions.tracon) {
    console.error('usage: node build-sectors.mjs <VATSpy.dat> <Boundaries.geojson> <TRACONBoundaries.geojson> --vatspy <tag> --tracon <tag> [--out file.json.gz]');
    process.exit(2);
  }
  const [dat, boundaries, tracon] = files.map((f) => readFileSync(f, 'utf8'));
  const out = opt('out') ?? join(dirname(fileURLToPath(import.meta.url)), '..', '..', 'src', 'WayPoint.Plugins', 'Vatsim', 'sectors.json.gz');
  const built = build(dat, JSON.parse(boundaries), JSON.parse(tracon), versions);
  const gz = gzipSync(Buffer.from(JSON.stringify(built), 'utf8'), { level: 9 });
  writeFileSync(out, gz);
  console.log(`${out}: ${built.firs.length} centres, ${built.uirs.length} groups, ${built.tracons.length} approaches, ${gz.length} bytes gzip`);
}
