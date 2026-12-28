// The tab Aircraft and the page of one type: how the pilot lands each type, the types, their airframes and the fuel. The figures are the
// core's; here they become sentences. The G leads and the rate stands beside it; a type without a limit of its own says so.
import { blockText, dayText, numberText, plural, shareText, untold } from '../../insights.ts';
import { REASON_WORDS } from '../../score.ts';
import type { Insights, LandingLimit, LogRow, TypeCard } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';
import { COUNTED_ONCE, NOT_WORKED_OUT } from './focus.ts';
import { hardFrom, sidesFor } from './last20.ts';
import { measuredBy } from './measured.ts';
import { landedAt } from './onRunway.ts';
import { G_METHOD, GOOD, limitSay, touchOf } from './touch.ts';
import { countedFor, having, wayTo, type Way } from './ways.ts';

export const words = {
  rates: 'How you land each type', types: 'Your types', meaning: 'What the words mean', airframes: 'Airframes', fuel: 'Fuel burn against plan', back: 'Aircraft', all: 'Show all',
  few: 'A chart starts with two landings wayPoint knows enough about.', trendFew: 'A trend starts with your fifth flight and two landings wayPoint knows enough about.',
};
/** The columns of the types and of the airframes, so wide each of them needs at least, and so many airframes stand there at first. */
export const tables = {
  types: { head: ['Type', 'Flights', 'Block time', 'Touchdown', 'Landing rate', 'Stable by 1,000 ft', 'Last flown'], least: 840 },
  airframes: { head: ['Registration', 'Flights', 'Block time', 'Touchdown', 'Landing rate', 'Fuel to plan', 'Last flown', 'Stands at'], least: 840 },
};
export const FEW = 8;
/** What each word of a landing says. A hard one is a word about the touchdown, never about the state of the aircraft. */
export const meaning = [
  { name: 'Soft', range: `under ${GOOD.from} G`, text: 'Fine, if you did not float for it.' }, { name: 'Good', range: `${GOOD.from} to ${GOOD.to} G`, text: 'Where an airliner usually lands.' },
  { name: 'Firm', range: `over ${GOOD.to} G`, text: 'Right on a wet or short runway.' }, { name: 'Hard', range: 'by type', text: 'From the limit of the type, or a general one.' },
];

const LAST = 20, WINDOW = 10, FIRST = 5, NONE = 'Not recorded', UNKNOWN = 'not known';
const list = (...parts: (string | false | null | undefined)[]) => parts.filter(Boolean).join(', ');
const nameOf = (type: TypeCard) => type.name ?? 'Type not told';
const missing = ({ counted, of }: { counted: number; of: number }, what: string) => (counted < of ? `${formatNumber(of - counted)} without ${what}` : '');
/** Kept on one line where the place is narrow. */
const whole = (text: string) => text.replaceAll(' ', '\u00a0');
const rowsOf = (view: Insights, type: TypeCard): LogRow[] => view.logbook.filter((r) => (r.aircraft ?? '') === type.key);

const middle = (values: readonly number[]) => { const v = [...values].sort((a, b) => a - b); return v.length ? (v[(v.length - 1) >> 1] + v[v.length >> 1]) / 2 : null; };
/** As the core does it: the median of the last ten that were recorded, from the fifth on. */
function rolling(values: readonly (number | null)[]): (number | null)[] {
  const told: number[] = [];
  return values.map((v) => { if (v === null) return null; told.push(v); return told.length < FIRST ? null : middle(told.slice(-WINDOW)); });
}

// ---- The top

/** How wide the middle half of the landings is. Null under five. */
function spreadOf(values: readonly number[]): number | null {
  if (values.length < FIRST) return null;
  const v = [...values].sort((a, b) => a - b), half = Math.floor(v.length / 2);
  return +(middle(v.slice(-half))! - middle(v.slice(0, half))!).toFixed(3);
}
/** The type that is landed most alike: in G, and by the rate only where no landing has a G. Only of two types or more with five landings each, in one measure, and only where one is steadier than all others. */
export function steadiest(types: readonly TypeCard[]): string | null {
  const by = (values: (t: TypeCard) => number[]) => types.flatMap((t) => { const spread = spreadOf(values(t)); return spread === null ? [] : [{ name: t.name, spread }]; }).sort((a, b) => a.spread - b.spread);
  const inG = by((t) => t.landings.map((l) => l.g)), all = types.some((t) => t.landings.length > 0) ? inG : by((t) => t.rates.map((r) => r.rate));
  return all.length > 1 && all[0].spread < all[1].spread ? all[0].name : null;
}

function topOf(view: Insights, most: TypeCard) {
  const { value } = most.blockMinutes, hours = value === null ? 0 : Math.round(value / 60), steady = view.withoutValues ? null : steadiest(view.types), left = most.blockMinutes.of - most.blockMinutes.counted;
  const known = most.name !== null && value !== null && value > 0;
  return {
    title: known ? `${hours > 0 ? plural(hours, 'hour') : blockText(value)} on the ${most.name}` : 'Your aircraft',
    say: steady && `Your steadiest landings are on the ${steady}.`,
    note: known && left > 0 ? `${plural(left, 'flight')} without a block time ${left === 1 ? 'is' : 'are'} not in it.` : null,
  };
}

// ---- Every landing by type

const NOT_YET = 'Not yet', FEW_G = 'G was recorded on too few landings.', NO_G = 'G was not recorded.', RATE = 'The landing rate is the vertical speed at main wheel contact.';
const limitsOf = (types: readonly TypeCard[]) => types.map((t) => limitSay(nameOf(t), t.limit)).join(' ');
const stripWords = { head: ['Type', 'Your typical landing', 'Hard from', 'Every landing'] as [string, string, string, string] };

export function ratesOf(view: Insights) {
  const { types, band } = view, strips = { ...stripWords, none: view.withoutValues ? NOT_WORKED_OUT : NONE }, sum = (of: (t: TypeCard) => number) => types.reduce((n, t) => n + of(t), 0), inG = sum((t) => t.landings.length), byRate = sum((t) => t.rates.length);
  const byG = inG >= 2 || byRate < 2;
  const chart = byG ? inG < 2 ? null : {
    ...strips, label: 'G at touchdown of every landing by aircraft type: soft, good, firm, and from where it is hard', scale: { from: 1, to: 2.4 }, band: GOOD, zones: ['soft', 'good', 'firm', 'hard'] as [string, string, string, string],
    signs: { in: 'soft or good', out: 'firm or hard', median: 'your typical landing' },
    types: types.map((t) => ({
      id: t.key, name: nameOf(t), landings: t.landings.map((l) => ({ value: l.g, inBand: l.word === 'soft' || l.word === 'good', figure: `${l.g.toFixed(2)} G` })),
      median: t.landings.length < 2 || t.g.value === null ? null : { value: t.g.value, figure: `${t.g.value.toFixed(2)} G` },
      limit: { at: t.limit.g, text: `hard ${t.limit.g}`, short: `${t.limit.g}` }, note: list(t.limit.general && 'general limit', waitsFor(view, t) ? 'not worked out yet' : missing(t.g, 'G')) || undefined,
    })),
  } : {
    // A logbook without G: by the rate, in the pilot's own band. No limit is known in it.
    ...strips, label: 'Landing rate of every landing by aircraft type, with your band', scale: { from: 0, to: 400 }, band, zones: ['under your band', 'your band', 'over your band', ''] as [string, string, string, string],
    signs: { in: 'in your band', out: 'outside your band', median: 'your typical landing' },
    types: types.map((t) => ({
      id: t.key, name: nameOf(t), landings: t.rates.map((r) => ({ value: r.rate, inBand: r.inBand, figure: `${numberText(r.rate)} ft/min` })),
      median: t.rates.length < 2 || t.rate.value === null ? null : { value: t.rate.value, figure: `${numberText(t.rate.value)} ft/min` }, limit: null, note: (waitsFor(view, t) ? 'not worked out yet' : missing(t.rate, 'a landing rate')) || undefined,
    })),
  };
  return {
    sub: byG ? 'Your own landings only, G at touchdown. The upright line is your typical landing; hard starts at the limit of each type.' : `Your own landings only, landing rate. The upright line is your typical landing. ${inG ? FEW_G : NO_G}`,
    chart, left: chart ? null : list(...types.map((t) => { const none = waitsFor(view, t) ? 'not worked out yet' : missing(t.g, 'G'); return none && `${nameOf(t)}: ${none}`; })) || null,
    how: { title: 'Landings by type', measure: measuredBy(view, `Every landing as a dot on one axis per type. The upright line is the median. ${byG ? '' : `${RATE} `}${G_METHOD} ${limitsOf(types)}`.trim()) },
  };
}

// ---- The types

const limitWords = ({ g, general }: LandingLimit) => (general ? `Hard from ${g} G, a general limit` : `Hard from ${g} G`);
/** What a table takes: its cells stand in the order of the columns. */
interface Cell { text: string; ways?: Way[]; under?: string; quiet?: boolean; strong?: boolean }
const cell = (text: string, under = ''): Cell => ({ text, under: under || undefined }), quiet = (text: string): Cell => ({ text, quiet: true });
const blockCell = ({ blockMinutes }: Pick<TypeCard, 'blockMinutes'>) => (blockMinutes.value === null ? quiet(NONE) : cell(blockText(blockMinutes.value), untold(blockMinutes)));
const countCell = ({ flights, sets }: { flights: number; sets?: { flights?: string } | null }): Cell => ({ ...cell(formatNumber(flights)), ...having(wayTo(sets, 'flights', flights)) });
const stableWays = ({ stable, sets }: TypeCard): Way[] => [...wayTo(sets, 'stable.stable', stable.stable), ...countedFor('stable at 1,000 ft', wayTo(sets, 'stable.judged', stable.judged, `${stable.stable} of `))];
const rateCell = ({ rate }: Pick<TypeCard, 'rate'>) => (rate.value === null ? quiet(NONE) : cell(`${numberText(rate.value)} ft/min`, untold(rate)));
const dayCell = (day: string, view: Insights) => cell(whole(dayText(day, view.today)));

/** What the figures of the rows are. */
export const typesOf = (view: Insights) => ({
  sub: 'Touchdown and landing rate are medians.',
  how: { title: words.types, measure: measuredBy(view, `Per aircraft type: flights, block time, the median landing and how often you were stable at 1,000 ft, of the last 20. ${G_METHOD} ${RATE}`) },
});
/** Its flights have no values yet: that is no "not recorded". */
const waitsFor = (view: Insights, { g, rate }: Pick<TypeCard, 'g' | 'rate'>) => view.withoutValues > 0 && g.value === null && rate.value === null;
export const typeRows = (view: Insights) => view.types.map((t) => {
  const waits = waitsFor(view, t) ? quiet(NOT_WORKED_OUT) : null, { stable } = t;
  return {
    id: t.key, name: nameOf(t), type: t.name, under: limitWords(t.limit),
    cells: [
      countCell(t), blockCell(t), waits ?? (t.g.value === null ? quiet(NONE) : { ...cell(`${t.g.value.toFixed(2)} G`, whole(missing(t.g, 'G'))), strong: true }), waits ?? rateCell(t),
      waits ?? (stable.judged ? { ...cell(`${stable.stable} of ${stable.judged}`, stable.cantTell ? `${stable.cantTell} not judged` : ''), ways: stableWays(t) } : quiet(shareText(stable))), dayCell(t.lastFlown, view),
    ],
  };
});

// ---- Its airframes, and the fuel

/** The airframes of these types, the one flown most first. Where each stands is where its newest flight ended. */
export function airframesOf(view: Insights, types: readonly TypeCard[]) {
  const all = types.flatMap((type) => type.airframes.map((a) => ({ a, type, flown: rowsOf(view, type).filter((r) => r.registration === a.registration) })));
  return {
    sub: view.withoutValues ? `${COUNTED_ONCE}.` : 'Touchdown and landing rate are the medians of each.',
    rows: all.sort((x, y) => y.a.flights - x.a.flights || y.a.lastFlown.localeCompare(x.a.lastFlown)).map(({ a, type, flown }) => {
      // The core has the rate of an airframe; the G comes from its flights, and only where all of them are here.
      const gs = flown.flatMap((r) => (r.g === null ? [] : [r.g])), g = flown.length === a.flights ? middle(gs) : null, waits = view.withoutValues ? quiet(NOT_YET) : null, end = a.registration === null || !flown.length ? null : landedAt(flown[0]);
      return {
        id: `${type.key} ${a.registration ?? '-'}`, name: a.registration ?? 'No registration recorded', ...(types.length > 1 && { beside: nameOf(type) }),
        cells: [
          countCell(a), blockCell(a), waits ?? (g === null ? quiet(NONE) : { ...cell(`${g.toFixed(2)} G`, whole(missing({ counted: gs.length, of: a.flights }, 'G'))), strong: true }), waits ?? rateCell(a),
          quiet(whole(UNKNOWN)), dayCell(a.lastFlown, view), end === null ? quiet(whole(UNKNOWN)) : cell(end),
        ],
      };
    }),
    how: { title: words.airframes, measure: measuredBy(view, 'Per airframe: flights, block time, the median landing, the last flight and the airport where that flight ended.') },
  };
}

/** What was burned is not measured. Only the last flight has its plan here, and the figure says that it is the plan's. */
export function fuelOf(view: Insights, type: TypeCard) {
  const [last] = view.logbook, { latest } = view.home, burn = last && latest?.id === last.id && (last.aircraft ?? '') === type.key ? latest.plan?.fuel.burnKg ?? null : null, why = REASON_WORDS[type.fuelReason];
  return {
    sub: burn === null ? nameOf(type) : `${nameOf(type)}, last flight`, plan: burn === null ? null : { label: 'Trip fuel', figure: formatNumber(Math.round(burn)), unit: 'kg', tag: { text: 'plan' } }, why,
    how: { title: 'Fuel', measure: { source: 'Nothing readable', age: 'No reading', method: why } },
  };
}

// ---- One type

export interface TypePoint { id: string; value: number | null; other?: boolean; inBand: boolean; name: string; figure: string; said: string; also?: string | null; usual: { value: number; figure: string } | null }

/** The last 20 landings on the type, in G; for a type without G by the rate. */
export function trendOf(view: Insights, type: TypeCard) {
  const all = rowsOf(view, type).reverse(), rows = all.slice(-LAST), { band } = view, inG = rows.filter((r) => r.g !== null && r.word !== null).length, byG = inG >= 2 || rows.filter((r) => r.rate !== null).length < 2;
  const values = all.map((r) => (byG ? (r.word === null ? null : r.g) : r.rate)), usual = view.withoutValues ? values.map(() => null) : rolling(values), from = all.length - rows.length, figure = (v: number) => (byG ? `${v.toFixed(2)} G` : `${numberText(v)} ft/min`);
  const points = rows.map((row, i): TypePoint => {
    const touch = touchOf(byG ? row : { g: null, word: null, rate: row.rate }, band), name = dayText(row.date, view.today), said = touch && `${touch.figure} ${touch.unit}`, other = byG && touch?.by === 'rate', median = usual[from + i];
    return {
      id: row.id, value: values[from + i], ...(other && { other }), inBand: !!touch?.held, name, figure: said ?? NONE, ...(byG && { also: other ? said : touch?.rate ?? null }),
      said: touch ? `${name}: ${list(said, touch.word, touch.rate, other && 'G not recorded')}.` : `${name}: the landing was not recorded.`, usual: median === null ? null : { value: median, figure: figure(median) },
    };
  });
  const recorded = points.filter((p) => p.value !== null || p.other).length, ready = type.flights >= FIRST && recorded >= 2, unrated = !view.withoutValues && missing(type.rate, '') && plural(type.rate.of - type.rate.counted, 'landing');
  const mixed = points.some((p) => p.other), hard = rows.some((r) => r.word === 'hard'), common = { usual: 'Usual, last 10', none: 'Not yet' }, signs = { none: 'not recorded', newest: 'the newest', usual: 'your usual, last 10' };
  const drawing = byG ? {
    ...common, label: 'G at touchdown of your last # flights on this type', head: ['Day', 'G at touchdown'] as [string, string], band: GOOD, scale: { from: 1.05, to: 1.7 }, side: sidesFor(hardFrom(rows, view)), other: { name: 'ft/min' }, also: { name: 'Landing rate', none: NONE },
    signs: { ...signs, in: mixed ? 'soft, good or in your band' : 'soft or good', out: mixed ? (hard ? 'firm, hard or outside your band' : 'firm or outside your band') : hard ? 'firm or hard' : 'firm' },
  } : {
    ...common, label: 'Landing rate of your last # flights on this type', head: ['Day', 'Landing rate'] as [string, string], band, scale: { from: 0, to: 400 }, side: [0, 200, 400].map((at) => ({ at, text: `${at}` })), lines: true,
    signs: { ...signs, in: 'in your band', out: 'outside your band', band: 'your band' },
  };
  return {
    title: ready ? 'Your last # flights on this type' : 'Landings on this type', sub: !ready ? null : byG ? 'G at touchdown. Softer is not better.' : `Landing rate. ${inG ? FEW_G : NO_G}`,
    chart: ready ? { ...drawing, points } : null, note: unrated ? `${unrated} on this type without a landing rate.` : null,
    how: { title: 'Landings on this type', measure: measuredBy(view, `One dot per landing. The quiet line is the rolling median of the last 10, from the fifth landing. ${G_METHOD} ${limitSay(nameOf(type), type.limit)} The landing rate is the vertical speed at main wheel contact.`) },
  };
}

export interface TypeFigure { id: string; label: string; figure?: string; ways?: Way[]; unit?: string; sign?: string; note?: string }
/** The word of a median by the limit of this type: judged as it is shown. */
const wordOf = (g: number, limit: number) => (g >= limit ? 'hard' : g > GOOD.to ? 'firm' : g >= GOOD.from ? 'good' : 'soft');

function figuresOf(view: Insights, type: TypeCard): TypeFigure[] {
  const { g, rate, blockMinutes, stable } = type, shown = g.value === null ? null : g.value.toFixed(2), byRate = rate.value === null ? { sign: waitsFor(view, type) ? NOT_WORKED_OUT : NONE } : { figure: numberText(rate.value), unit: 'ft/min' };
  const touch = touchOf({ g: null, word: null, rate: rate.value }, view.band), judged = waitsFor(view, type) ? NOT_WORKED_OUT : shareText(stable);
  return [
    ...(shown === null ? [{ id: 'landing', label: 'Median landing', ...byRate, ...(touch && { unit: `ft/min, ${touch.word}` }), note: list(touch && 'G not recorded', touch && untold(rate)) || undefined }]
      : [{ id: 'landing', label: 'Median landing', figure: shown, unit: `G, ${wordOf(Number(shown), type.limit.g)}`, note: missing(g, 'G') || undefined }, { id: 'rate', label: 'Median landing rate', ...byRate, note: (rate.value !== null && untold(rate)) || undefined }]),
    { id: 'block', label: 'Block time', ...(blockMinutes.value === null ? { sign: NONE } : { figure: blockText(blockMinutes.value) }), note: (blockMinutes.value !== null && untold(blockMinutes)) || undefined },
    { id: 'landings', label: 'Landings', figure: formatNumber(type.flights), ways: countedFor('landings', wayTo(type.sets, 'flights', type.flights)) },
    { id: 'stable', label: 'Stable by 1,000 ft', ...(stable.judged ? { figure: `${stable.stable} of ${stable.judged}`, ways: stableWays(type), note: stable.cantTell ? `${stable.cantTell} not judged` : undefined } : { sign: judged }) },
  ];
}

/** Null: the logbook has no such type. */
export function typeOf(view: Insights, key: string | undefined) {
  const type = view.types.find((t) => t.key === key);
  if (!type) return null;
  const { g, general } = type.limit;
  return {
    title: nameOf(type), type: type.name, ways: wayTo(type.sets, 'flights', type.flights), sub: `${plural(type.flights, 'flight')} since ${dayText(type.firstFlown, view.today)}, last flown ${whole(dayText(type.lastFlown, view.today))}`,
    figures: figuresOf(view, type), limit: general ? `Hard from ${g} G, a general limit: wayPoint has no figure for this type.` : `Hard from ${g} G, the limit of this type.`,
    how: { title: 'This type', measure: measuredBy(view, `Per aircraft type: block hours, landings, the median landing and how often you were stable at 1,000 ft, of the last 20. ${G_METHOD} ${limitSay(nameOf(type), type.limit)}`) },
    trend: trendOf(view, type), airframes: airframesOf(view, [type]), fuel: fuelOf(view, type),
  };
}

/** The tab. Null before the first recorded flight: what was brought in has no landing and no type. */
export function aircraftOf(view: Insights) {
  // The core puts the type with the most flights first.
  const [most] = view.types;
  return most ? { top: topOf(view, most), rates: ratesOf(view), types: { ...typesOf(view), rows: typeRows(view) }, airframes: airframesOf(view, view.types), fuel: fuelOf(view, most) } : null;
}
export type AircraftTab = NonNullable<ReturnType<typeof aircraftOf>>;
export type OneTypePage = NonNullable<ReturnType<typeof typeOf>>;
