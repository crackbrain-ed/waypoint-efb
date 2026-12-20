// Invented approaches for the page's tests and its screen checks, as `GET /api/insights/approaches` answers.
import type { ApproachesView, ApproachPoint, FlownApproach } from '../state.ts';

const PATH = 318.4;

/** One approach that ends `late` ft off the path at 1,000 ft, with the flaps and the gear at their usual places moved by `shift` nm. */
export function anApproach(n: number, over: Partial<FlownApproach> = {}): FlownApproach {
  const shift = ((n * 7) % 5) / 10 - 0.2;
  const points: ApproachPoint[] = Array.from({ length: 41 }, (_, i) => {
    const distanceNm = 10 - i * 0.25;
    const off = Math.sin(distanceNm * 0.9 + n * 1.7) * distanceNm * 11 + (n % 3 - 1) * distanceNm * 4;
    return {
      distanceNm, heightFt: Math.max(0, Math.round(distanceNm * PATH + off)), speedKt: 136 + Math.max(0, distanceNm - 4) * 8, sinkFpm: 720,
      flaps: distanceNm > 8.5 + shift ? 1 : distanceNm > 5 + shift ? 2 : distanceNm > 3.7 + shift ? 3 : 4, gearDown: distanceNm <= 6.4 + shift,
    };
  });
  return {
    id: `example-logbook-${41 - n}`, date: n === 0 ? '2026-01-09' : '2026-01-02', from: 'XQAB', to: 'XQAA', aircraft: 'XTRI', touchdownSpeedKt: 136,
    stable1000: true, stable500: true, flapsReason: null, gearReason: null, points, ...over,
  };
}

export const someApproaches = (count: number, leftOut = 0): ApproachesView => ({ approaches: Array.from({ length: count }, (_, n) => anApproach(n)), leftOut });
