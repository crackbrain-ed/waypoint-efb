// ATC on the line ahead: the core's spans as stretches of it, and a mark where the next sectors begin. Whoever is online by the last reading
// is only likely there, and what is not known claims nothing.
import type { AtcSpan, Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import { fresh, nobodyMissed, stationKind } from './atc.ts';
import { gateAt, milesAhead, PARKED, type LineMark, type LineStretch } from './linePlace.ts';
import type { Page } from './values.ts';

type Kind = 'aheadAtc' | 'aheadNoAtc' | 'aheadUnknown';
const has = (spans: AtcSpan[], kind: AtcSpan['kind'], nm: number) => spans.some((x) => x.kind === kind && x.fromNm <= nm && nm < x.toNm);

/** From the aircraft to on blocks, without a gap. */
export function sectorsOf(s: Snapshot, page: Page, here: number): { stretches: LineStretch[]; marks: LineMark[] } {
  const place = milesAhead(s, here), on = live.flownOn(s)?.value, spans = live.atcSpans(s) ?? [], unknown: LineStretch = { from: here, to: PARKED, kind: 'aheadUnknown', label: null };
  if (page.lost || !place || !on || on === 'offline' || !fresh(s) || !spans.length) return { stretches: [unknown], marks: [] };
  const toGo = live.toGo(s)!, sure = nobodyMissed(s, page);
  const cuts = [...new Set([0, toGo, ...spans.flatMap((x) => [x.fromNm, x.toNm])])].filter((nm) => nm >= 0 && nm <= toGo).sort((a, b) => a - b), stretches: LineStretch[] = [];
  const add = (from: number, to: number, kind: Kind) => {
    const last = stretches.at(-1);
    if (last?.kind === kind) last.to = to;
    else if (to > from) stretches.push({ from, to, kind, label: null });
  };
  cuts.slice(1).forEach((to, i) => {
    const mid = (cuts[i] + to) / 2;
    add(place(cuts[i]), place(to), has(spans, 'station', mid) ? 'aheadAtc' : sure && has(spans, 'noneSeen', mid) && !has(spans, 'unknown', mid) ? 'aheadNoAtc' : 'aheadUnknown');
  });
  // The route ends at the landing. Who has the taxi is told beside the numbers.
  add(gateAt.ld, PARKED, 'aheadUnknown');
  const marks = spans.filter((x) => x.kind === 'station' && !x.here && x.fromNm > 0 && x.fromNm < toGo).map((x): LineMark => {
    const station = stationKind(x.callsign ?? '');
    return { at: place(x.fromNm), kind: 'sector', label: x.name ?? x.callsign ?? '', frequency: x.frequency, ...(station && { station }), likely: true };
  });
  return { stretches, marks: marks.filter((m) => m.label) };
}
