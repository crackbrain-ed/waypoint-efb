// How high the sun stands over a place at a time, in degrees above the horizon. Only the place and UTC go in: no request, no clock and no zone
// of the PC. The short formulas of the Astronomical Almanac hold to a hundredth of a degree for a century around 2000, far finer than a sky.

export interface Spot { lat: number; lon: number }

/** The sun is seen to rise and set here: half of its disc, and what the air bends. */
export const HORIZON = -0.833;

const RAD = Math.PI / 180, DAY = 86400000;
/** 1 January 2000, 12:00 UTC. */
const EPOCH = Date.UTC(2000, 0, 1, 12);

export const isSpot = (spot: Partial<Spot> | null | undefined): spot is Spot =>
  !!spot && Number.isFinite(spot.lat) && Number.isFinite(spot.lon) && Math.abs(spot.lat!) <= 90 && Math.abs(spot.lon!) <= 180;

/** Null for a place or a time that can't be one. */
export function sunHeight(spot: Spot | null, time: number | null): number | null {
  // Further off than this no date can be written.
  if (!isSpot(spot) || time === null || !Number.isFinite(time) || Math.abs(time) > 8.64e15) return null;
  const n = (time - EPOCH) / DAY, turn = (deg: number) => (((deg % 360) + 360) % 360) * RAD;
  const mean = turn(357.528 + 0.9856003 * n), along = turn(280.46 + 0.9856474 * n + 1.915 * Math.sin(mean) + 0.02 * Math.sin(2 * mean)), tilt = (23.439 - 0.0000004 * n) * RAD;
  const down = Math.asin(Math.sin(tilt) * Math.sin(along)), right = Math.atan2(Math.cos(tilt) * Math.sin(along), Math.cos(along));
  const hour = turn(280.46062 + 360.98564737 * n + spot.lon) - right, lat = spot.lat * RAD;
  const up = Math.sin(lat) * Math.sin(down) + Math.cos(lat) * Math.cos(down) * Math.cos(hour);
  return Math.asin(Math.min(1, Math.max(-1, up))) / RAD;
}
