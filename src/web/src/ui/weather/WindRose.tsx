import { NARROW, outward, type Box } from '../lib/chart.ts';
import { FROM_ABOVE } from '../lib/plane.ts';
import { Beyond, beyondSay, Chart, ChartKey, chosenAt, Dot, type Picked, type Signs, type Together } from '../data/Chart.tsx';
import { Air, blowsTo, LEAST, scattered, strength, type Wind } from './WindStream.tsx';

export interface RoseLanding {
  id: string;
  /** "22 Dec, XEXB to XEXA, runway 24". */
  name: string;
  /** Along and across its own runway. */
  wind: Wind;
  /** "8 kt ahead, 9 kt from the right". */
  text: string;
  /** Close to the centreline; null: not known. */
  near: boolean | null;
  /** "About 10 ft off the centreline, 1.24 G." */
  more: string;
}
interface Data {
  /** From the oldest to the newest. */
  landings: readonly RoseLanding[];
  words: { /** How the drawing is read. */ lead: string; unit: string; beyond: string; more: readonly [string, string]; together: Together };
  head: readonly [string, string, string];
  chosen?: string;
}
export interface WindRoseProps extends Omit<Data, 'chosen'> {
  /** The drawing in one sentence. */
  label: string;
  signs: { newest: string; in: string; out: string; none: string };
  pick: Picked;
}

const signOf = ({ near }: RoseLanding): 'in' | 'out' | 'none' => (near === null ? 'none' : near ? 'in' : 'out');

/** Room around the widest circle, for the line around a landing on it. */
const PAD = 12;
/** From the middle to where the air stops before the aircraft, and from a landing to where its air begins. */
const NOSE = 18, FROM = 12;
const radiusOf = (width: number) => Math.min(width < 400 ? 140 : 170, width / 2 - PAD);
const edges = () => ({ left: 0, right: 0, top: 0, bottom: 0 });
const height = (width: number) => 2 * (radiusOf(width) + PAD);
const table = ({ landings, head }: Data) => ({ head, rows: landings.map((l) => ({ id: l.id, cells: [l.name, l.text, l.more] })) });

/** Where a wind stands. The widest circle is 20 kt, or 40 where one is stronger; beyond that it stands on the circle. Everything in the drawing asks here. */
function placesIn({ landings }: Data, box: Box) {
  const r = radiusOf(box.width), middle = r + PAD, most = landings.some((l) => { const kt = strength(l.wind); return kt > 20 && kt <= 40; }) ? 40 : 20;
  const spot = ({ wind }: RoseLanding) => { const kt = strength(wind), far = (Math.min(kt, most) / most) * r, way = kt ? { x: -wind.across / kt, y: wind.along / kt } : { x: 0, y: 0 }; return { way, far, beyond: kt > most, x: middle + way.x * far, y: middle + way.y * far }; };
  return { r, middle, most, spot };
}
/** The words of the circles stand on the slant with the fewest landings under them. */
function slantOf(all: readonly { x: number; y: number }[], middle: number, r: number) {
  const under = ([x, y]: readonly [number, number]) => all.filter((p) => { const [along, up] = [(p.x - middle) * x, (p.y - middle) * y]; return along > r * 0.15 && along < r * 0.75 + 30 && up > r * 0.1 && up < r * 0.75 + 14; }).length;
  return ([[1, 1], [-1, 1], [1, -1], [-1, -1]] as const).reduce((best, one) => (under(one) < under(best) ? one : best));
}

function draw(data: Data, box: Box) {
  const { r, middle: c, most, spot } = placesIn(data, box), { landings, words } = data, all = landings.map((l) => ({ ...l, at: spot(l), sign: signOf(l) })), newest = all.at(-1), chosen = all.find((l) => l.id === data.chosen) ?? newest!;
  const [right, down] = slantOf(all.map((l) => l.at), c, r), tail = ({ x, y, way, far }: ReturnType<typeof spot>) => { const long = Math.min(far - 10, 8 + far * 0.22); return far > 14 ? `M${x.toFixed(1)} ${y.toFixed(1)}l${(-way.x * long).toFixed(1)} ${(-way.y * long).toFixed(1)}` : ''; };
  const { at } = chosen, room = at.far - FROM - NOSE, kt = strength(chosen.wind), blows = kt >= LEAST && room > FROM;
  return (
    <>
      <rect className="wl-runway-view__ground" x={c - 9} y={c - r} width="18" height={2 * r} />
      <path className="wl-runway-view__centre" d={`M${c} ${c - r + 8}V${c + r - 8}`} />
      {[4, 2, 1].map((part) => {
        const q = (r / part) * Math.SQRT1_2, last = part === 1;
        return (
          <g key={part}>
            <circle className={last ? 'wl-runway-view__tick' : 'wl-chart__grid'} fill="none" cx={c} cy={c} r={r / part} />
            <text className="wl-chart__word" x={c + right * (last ? q - 8 : q + 4)} y={c + down * (last ? q - 8 : q + 6) + 5} textAnchor={(right > 0) === last ? 'end' : 'start'}>{most / part} {words.unit}</text>
          </g>
        );
      })}
      <path className="wl-wind-rose__aircraft" d={FROM_ABOVE} transform={`translate(${c} ${c})`} />
      <path className="wl-runway-view__across" opacity=".7" d={all.filter((l) => l !== chosen || !blows).map((l) => tail(l.at)).join('')} />
      {/* The ground around each keeps those apart that lie close together. The one with the line comes last, so that none lies over it. */}
      {[...all.filter((l) => l !== chosen), chosen].map((l) => (
        <g data-beyond={l.at.beyond || undefined} key={l.id}>
          {l.at.beyond ? <path className="wl-chart__dot" data-sign={l.sign} data-newest={l === newest || undefined} d={outward(l.at.x, l.at.y, l.at.way)} />
            : <><circle className="wl-point-field__ground" cx={l.at.x} cy={l.at.y} r={l.sign === 'none' ? 4 : 6} /><Dot x={l.at.x} y={l.at.y} kind={l.sign} size={l === newest ? 5 : 4} newest={l === newest} /></>}
        </g>
      ))}
      {blows && (
        <g data-blows="" transform={`translate(${at.x.toFixed(1)} ${at.y.toFixed(1)}) rotate(${blowsTo(chosen.wind).toFixed(1)})`}>
          <Air at={scattered(3).map((p) => ({ x: FROM + p.x * room, y: p.y * 7 - 3.5 }))} turn={0} kt={kt} few shape={<rect x={FROM} y="-6" width={room} height="12" />} />
        </g>
      )}
      <circle className="wl-runway-view__newest" cx={at.x} cy={at.y} r="10" />
    </>
  );
}
/** The true winds of those that lie beyond the drawing, the newest first. */
function under(data: Data, box: Box) {
  const { spot } = placesIn(data, box), far = data.landings.filter((l) => spot(l).beyond).reverse();
  return far.length > 0 && <Beyond text={beyondSay(data.words.beyond, far.map((l) => `${l.name}, ${l.text}`), data.words.more)} />;
}
const signsOf = (landings: readonly RoseLanding[], words: WindRoseProps['signs']): Signs => {
  const newest = landings.at(-1)!, kinds = (['in', 'out', 'none'] as const).filter((kind) => landings.some((l) => signOf(l) === kind)), last = signOf(newest);
  return [...kinds.map((kind) => ({ kind, text: words[kind] })), ...(last === 'none' ? [] : [{ kind: { drawn: <Dot x={12} y={8} kind={last} size={5} newest />, air: 6 }, text: words.newest }])];
};
const pointsOf = (data: Data) => data.landings.map((l) => ({ id: l.id, name: l.name, said: <>{l.name}: <b>{l.text}.</b> {l.more}</> }));
const spotsOf = (data: Data, box: Box) => { const { spot } = placesIn(data, box); return data.landings.map((l) => ({ id: l.id, x: spot(l).x, y: spot(l).y, place: `${l.wind.along} ${l.wind.across}` })); };

/** The wind of each landing, seen along its runway with the landing upwards: it stands where its wind came from. */
export function WindRose({ label, signs, pick, ...given }: WindRoseProps) {
  const { landings, words } = given, data: Data = { ...given, chosen: landings[chosenAt(landings, pick.value)]?.id };
  if (!landings.length) return null;
  return (
    <div className="wl-wind-rose">
      <Chart label={label} data={data} draw={draw} table={table} edges={edges} height={height} under={under} pick={{ ...pick, value: data.chosen!, of: pointsOf, spots: spotsOf, together: words.together, pressed: true }} />
      <div><p>{words.lead}</p><ChartKey signs={signsOf(landings, signs)} /></div>
    </div>
  );
}
