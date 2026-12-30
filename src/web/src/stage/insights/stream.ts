// The air along a flight, for its drawing: the wind along the way, rough air told and met, and where ATC was online. What was not kept is said and never drawn.
import type { FlightMoments, ToldSide } from '../../state.ts';
import { alongText } from './flight.ts';
import { placesOf } from './minutes.ts';
import type { Slip } from './slip.ts';

export const streamWords = { wind: 'the wind on the way: wider and quicker is stronger', atc: 'ATC online' };
interface Span { from: number; to: number }
export interface Stream {
  wind: { at: number; kt: number | null }[];
  most: { at: number; text: string; short: string } | null;
  told: (Span & { text: string }) | null;
  met: (Span & { text?: string })[];
  atc: Span[];
  signs: { wind?: string; told?: string; met?: string; atc?: string };
  said: string;
  /** What was not kept or can't be told, in sentences. */
  notes: string[];
}

/** The wind of every minute in the air, and that of the touchdown. A value between two like itself adds nothing. */
function windOf(moments: FlightMoments, slip: Pick<Slip, 'moments' | 'base' | 'end'>): Stream['wind'] {
  const { touchdown, marks } = moments, [, , { flown: up }, { flown: down }] = slip.moments, shift = (Date.parse(moments.from) - slip.base) / 60_000;
  if (up === null || down === null) return [];
  const end = marks.touchdown === null || touchdown.along === null ? null : Math.min(down, marks.touchdown + shift);
  const all = placesOf(moments, slip).filter(({ at }) => at >= up && at <= down && !(end !== null && at >= end)).map(({ at, row, ground }) => ({ at, kt: ground ? null : row.along }));
  if (end !== null) all.push({ at: end, kt: touchdown.along });
  return all.filter(({ kt }, i) => !i || i === all.length - 1 || kt !== all[i - 1].kt || kt !== all[i + 1].kt);
}
/** The strongest; of several as strong the one nearest to the middle of the flight. */
function mostOf(wind: Stream['wind']): Stream['most'] {
  const known = wind.filter((w): w is { at: number; kt: number } => w.kt !== null && w.kt !== 0), middle = known.length ? (known[0].at + known.at(-1)!.at) / 2 : 0;
  if (!known.length) return null;
  const { at, kt } = known.reduce((best, w) => (Math.abs(w.kt) - Math.abs(best.kt) || Math.abs(best.at - middle) - Math.abs(w.at - middle)) > 0 ? w : best);
  return { at, text: `${alongText(kt)} at most`, short: alongText(kt) };
}
const missing = (what: string, ...sides: ToldSide[]) => ({ what, kept: !sides.every((s) => s.reason === 'notKept') });

export function streamOf(moments: FlightMoments, slip: Pick<Slip, 'moments' | 'base' | 'end'>): Stream {
  const { rough: { stretch, told, came, met }, rows, atc, from, reason } = moments, shift = (Date.parse(from) - slip.base) / 60_000, [, , { flown: up }, { flown: down }] = slip.moments;
  const wind = windOf(moments, slip), most = mostOf(wind), places = placesOf(moments, slip), end = slip.end ?? places.at(-1)?.at ?? 0;
  const span = (s: Span): Span => ({ from: Math.max(0, s.from + shift), to: Math.min(end, s.to + shift) });
  const outcome = came.value === null ? '' : came.value ? ', came' : ', did not come';
  const online = places.flatMap(({ at, row }, i): Span[] => (atc[row.atc]?.state === 'station' && places[i + 1] ? [{ from: at, to: places[i + 1].at }] : []));
  const inAir = places.filter(({ at }) => up !== null && at >= up && (down === null || at < down)), alone = met.length > 0 && met.every((m) => m.told.value === 0);
  const said = [
    most && `The wind along the way was ${most.text}.`,
    told.value ? `Rough air was told${came.value === null ? '' : came.value ? ' and came' : ' and did not come'}.` : met.length ? `Rough air came${told.value === 0 ? ' and was not told' : ''}.` : null,
  ].filter(Boolean).join(' ');
  const lost = reason ? [] : [
    ...(told.value === null && came.value === null ? [missing('rough air', told, came)] : told.value === null ? [missing('whether rough air was told', told)] : came.value === null ? [missing('whether rough air came', came)] : told.value && !stretch ? [{ what: 'where rough air was told', kept: false }] : []),
    ...(inAir.length && inAir.every(({ row }) => atc[row.atc]?.state === 'notKept') ? [{ what: 'where ATC was online', kept: false }] : []),
  ];
  // Its place is lost, so no drawing says what came of it.
  const placeless = !reason && told.value && !stretch && came.value !== null ? [`Rough air was told${came.value ? ' and came' : ' and did not come'}.`] : [];
  const ends = [...(up === null ? ['take-off'] : []), ...(down === null ? ['landing'] : [])], open = ends.length > 0 && rows.some((r) => r.along !== null) ? [`wayPoint doesn't know the ${ends.join(' or the ')}, so the wind along the way is not drawn.`] : [];
  const line = (start: string, some: typeof lost) => (some.length ? [`${start}: ${some.map((l) => l.what).join(' and ')}.`] : []);
  return {
    wind, most, said,
    told: stretch && told.value ? { ...span(stretch), text: `rough air told${outcome}` } : null,
    met: met.map((m) => ({ ...span(m), ...(m.told.value === 0 ? { text: 'rough air came, not told' } : m.told.value === null || !stretch ? { text: 'rough air met' } : {}) })),
    atc: online.reduce<Span[]>((all, one) => (all.at(-1)?.to === one.from ? [...all.slice(0, -1), { from: all.at(-1)!.from, to: one.to }] : [...all, one]), []),
    signs: {
      ...(most && { wind: streamWords.wind }), ...(stretch && told.value && { told: `rough air told${came.value === 0 ? ', did not come' : ''}` }), ...(met.length > 0 && { met: `rough air met${alone ? ', not told' : ''}` }), ...(online.length > 0 && { atc: streamWords.atc }),
    },
    notes: [...open, ...placeless, ...line('Not recorded with this flight', lost.filter((l) => !l.kept)), ...lost.filter((l) => l.kept).map(({ what }) => `wayPoint doesn't know ${what === 'rough air' ? 'about rough air' : what}.`)],
  };
}
