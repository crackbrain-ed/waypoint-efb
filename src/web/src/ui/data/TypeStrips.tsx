import { freeRoom, wordWidth, type Box } from '../lib/chart.ts';
import { Chart, Dot, type Signs } from './Chart.tsx';

export interface StripType {
  id: string;
  /** "Example Twinjet". */
  name: string;
  /** From the oldest to the newest: soft or good is filled, firm or hard is hollow, in the same colour. */
  landings: readonly { value: number; inBand: boolean; figure: string }[];
  /** The middle one of them. */
  median: { value: number; figure: string } | null;
  /** From here a landing on this type is hard: "hard 2.2", and "2.2" on a phone. */
  limit?: { at: number; text: string; short: string } | null;
  /** What is left out, or why there is no landing: "3 without G". */
  note?: string;
}
interface Data {
  types: readonly StripType[];
  /** What is shown at least. A landing or a limit beyond it makes it wider. */
  scale: { from: number; to: number };
  band: { from: number; to: number };
  /** Under the strips: before the band, in it, after it, and from the limit on. The last one stands there on a phone, where a limit is only its figure. */
  zones: readonly [string, string, string, string];
  /** The columns of its table: the type, the median, from where it is hard, every landing. */
  head: readonly [string, string, string, string];
  /** In the table, where there is none. */
  none: string;
  narrow?: boolean;
}
export interface TypeStripsProps extends Data {
  /** The chart in one sentence. */
  label: string;
  signs: { in: string; out: string; median: string };
  /** Shown before the first landing. */
  empty: string;
}

const ROW = 62, HIGH = 30, FOOT = 24;
/** The names stand beside the strips where the longest takes at most a third of the width; else over them. */
const SHARE = 0.34;
const beside = ({ types, narrow }: Data, width: number) => { const long = Math.max(...types.flatMap((t) => [wordWidth(t.name), wordWidth(t.note ?? '')])) + 20; return !narrow && long <= width * SHARE ? Math.max(150, long) : 0; };
const edges = (data: Data, width: number) => ({ left: beside(data, width), right: 0, top: 0, bottom: FOOT });
const briefly = (data: Data): Data => ({ ...data, narrow: true, types: data.types.map((t) => ({ ...t, limit: t.limit && { ...t.limit, text: t.limit.short } })) });
const table = ({ types, head, none }: Data) => ({
  head, rows: types.map((t) => ({ id: t.id, cells: [t.name, t.median?.figure ?? none, t.limit?.text ?? none, [...t.landings.map((l) => l.figure), ...(t.note ? [t.note] : [])].join(', ') || none] })),
});
/** As much of a name as there is room for; all of it is in the table. */
const cut = (text: string, room: number) => { if (wordWidth(text) <= room) return text; return `${text.slice(0, Math.max(1, Math.floor(room / wordWidth('a')) - 3)).trimEnd()}...`; };

function draw({ types, scale, band, zones, narrow }: Data, box: Box) {
  const values = types.flatMap((t) => t.landings.map((l) => l.value)), limits = types.flatMap((t) => (t.limit ? [t.limit.at] : []));
  const from = Math.min(scale.from, ...values.map((v) => v - 0.03)), to = Math.max(scale.to, ...values.map((v) => v + 0.03), ...limits.map((v) => v + 0.2)), over = box.left === 0;
  const x = (v: number) => box.left + 5 + ((v - from) / (to - from)) * (box.right - box.left - 10), first = Math.min(to, ...limits);
  const zone = (kind: string, a: number, b: number, y: number) => b > a && <rect className="wl-type-strips__zone" data-kind={kind} x={x(a)} y={y - HIGH / 2} width={x(b) - x(a)} height={HIGH} />;
  const middles = [(from + band.from) / 2, (band.from + band.to) / 2, (band.to + first) / 2, ...(narrow && limits.length ? [(Math.max(...limits) + to) / 2] : [])];
  const free = freeRoom(box.width), words = middles.map((v, i) => ({ x: x(v), y: box.height - 6, text: zones[i] }));
  return (
    <>
      {types.map((t, row) => {
        const y = (row + (over ? 0.68 : 0.5)) * ROW, end = t.limit?.at ?? to, name = cut(t.name, over ? box.width : box.left - 12), rest = t.note && over ? box.width - wordWidth(name) - 12 : 0;
        // The word of the limit stands at the left or the right of its part, where no landing is; else only the table has it.
        const wide = t.limit ? wordWidth(t.limit.text) : 0, word = [x(end) + 6, x(to) - wide - 6].find((at) => at + wide <= x(to) && t.landings.every((l) => x(l.value) < at - 5 || x(l.value) > at + wide + 5));
        return (
          <g key={t.id}>
            <text className="wl-type-strips__name" x="0" y={over ? y - 22 : t.note ? y - 3 : y + 5}>{name}</text>
            {t.note && <text className="wl-chart__word" x={over ? box.width : 0} y={over ? y - 22 : y + 15} textAnchor={over ? 'end' : 'start'}>{over ? rest > 40 && cut(t.note, rest) : cut(t.note, box.left - 12)}</text>}
            {zone('soft', from, band.from, y)}{zone('good', band.from, band.to, y)}{zone('firm', band.to, end, y)}{zone('hard', end, to, y)}
            {t.limit && word !== undefined && <text className="wl-type-strips__name" x={word} y={y + 5}>{t.limit.text}</text>}
            {/* Landings with the same figure lie beside each other. */}
            {t.landings.map((l, i) => <Dot x={x(l.value)} y={y + (((i * 7) % 5) - 2) * 4} kind={l.inBand ? 'in' : 'out'} size={3} key={t.landings.length - i} />)}
            {t.median && <path className="wl-type-strips__median" d={`M${x(t.median.value)} ${y - HIGH / 2 - 2}V${y + HIGH / 2 + 2}`} />}
          </g>
        );
      })}
      {words.map((w) => free({ ...w, anchor: 'middle' }, w.text) && <text className="wl-chart__word" x={w.x} y={w.y} textAnchor="middle" key={w.text}>{w.text}</text>)}
    </>
  );
}

const signsOf = (signs: TypeStripsProps['signs']) => ({ types }: Data): Signs => [
  ...(types.some((t) => t.landings.some((l) => l.inBand)) ? [{ kind: 'in' as const, text: signs.in }] : []), ...(types.some((t) => t.landings.some((l) => !l.inBand)) ? [{ kind: 'out' as const, text: signs.out }] : []),
  ...(types.some((t) => t.median) ? [{ kind: { drawn: <path className="wl-type-strips__median" d="M12 1V15" />, air: 10 }, text: signs.median }] : []),
];

/** A strip for each type with a point for every landing on it, and a mark at the middle one. */
export function TypeStrips({ label, signs, empty, ...data }: TypeStripsProps) {
  return <Chart label={label} data={data} draw={draw} table={table} short={briefly} edges={edges} height={() => data.types.length * ROW + FOOT} empty={data.types.length ? undefined : empty} signs={signsOf(signs)} />;
}
