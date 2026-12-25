// The scenes whose cost is measured (scripts/lineCost.mjs) and capped (lineCost.test.ts), each in three kinds of weather, and what the sim would
// have read some seconds later.
import type { Snapshot } from '../state.ts';
import { stageViews } from './stageViews.ts';

const scenes = { book: stageViews.dispatch.book, file: stageViews.dispatch.fill, taxi: stageViews.stages.taxiOut, climb: stageViews.stages.climb, cruise: stageViews.cruise.flying, descent: stageViews.stages.descent };
export type CostScene = keyof typeof scenes;
export const costScenes = Object.keys(scenes) as CostScene[];
export const costWeathers = ['wind', 'rain', 'none'] as const;
export type CostWeather = typeof costWeathers[number];

const REPORT = { wind: { weather: [], clouds: [], noClouds: true, windFromDeg: 250, windKt: 24 }, rain: { weather: ['+RA'], clouds: [{ cover: 'OVC', baseFt: 1200, kind: null }], noClouds: false, windKt: 0 }, none: { weather: [], clouds: [], noClouds: true, windKt: 0 } };
/** A scene in one kind of weather: both airports report it, and only `wind` has wind on the way. */
export function costView(scene: CostScene, weather: CostWeather): Snapshot {
  const [s] = scenes[scene](), f = s.flight!;
  for (const w of [f.weather?.departure, f.weather?.arrival]) if (w?.report) Object.assign(w.report, structuredClone(REPORT[weather]));
  if (weather !== 'wind') {
    if (s.values?.windSpeed) Object.assign(s.values.windSpeed, { value: 0 });
    for (const w of f.sector?.winds ?? []) w.kt = null;
  }
  return s;
}

/** The same flight so many seconds later, as the sim would have read it: time, way and, in the climb and the descent, height. */
export function later(from: Snapshot, seconds: number): Snapshot {
  const s = structuredClone(from), was = Date.parse(from.now), now = new Date(was + seconds * 1000).toISOString();
  s.now = now;
  if (!s.values) return s;
  for (const v of Object.values(s.values) as { state: string; at?: string | null }[]) if (v.state === 'ok') v.at = now;
  if (s.sim.lastSampleAt) s.sim.lastSampleAt = now;
  const nm = Number(s.values.groundSpeed?.value ?? 0) * seconds / 3600, feet = Number(s.values.verticalSpeed?.value ?? 0) * seconds / 60;
  for (const v of [s.values.altitude, s.values.pressureAltitude]) if (typeof v?.value === 'number') v.value += feet;
  const place = s.flight?.place as Record<string, unknown> | null | undefined;
  if (place && typeof place.toGoNm === 'number') {
    for (const key of ['toGoNm', 'todNm', 'tocNm']) if (typeof place[key] === 'number') place[key] = Math.max(0, (place[key] as number) - nm);
    const ahead = (p: { distanceNm: number }) => ({ ...p, distanceNm: p.distanceNm - nm });
    place.upcoming = ((place.upcoming as { distanceNm: number }[] | undefined) ?? []).map(ahead).filter((p) => p.distanceNm > 0);
    if (place.next) place.next = ahead(place.next as { distanceNm: number });
    // What lies ahead is told from the aircraft.
    for (const a of [...(s.flight!.atc?.spans ?? []), ...(s.flight!.warning ? [s.flight!.warning] : [])]) { a.fromNm = 'here' in a && a.here ? a.fromNm : a.fromNm - nm; a.toNm -= nm; }
    for (const n of s.flight!.atc?.next ?? []) if (n.distanceNm !== null) n.distanceNm -= nm;
  }
  return s;
}
