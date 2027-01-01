// The airports of a flight on its page: their words in the foot, their cities and their weather behind it or on the line, and the light under
// the line. One picture of it for the page and for the gallery. It is given everything it says.
import { useMemo, useSyncExternalStore, type ReactNode } from 'react';
import { useLevelRows } from './level.ts';
import { useWeather } from './moves.ts';
import { usePhone } from './phone.ts';
import { useQuiet } from './quiet.ts';
import type { Box, View } from '../line/geometry.ts';
import { WindArrow, WindArrows, type WindOver } from '../line/WindArrow.tsx';
import { CityBackdrop } from '../weather/CityBackdrop.tsx';
import { Conditions } from '../weather/Conditions.tsx';
import type { Weather } from '../weather/shapes.ts';
import { SunMark, sunPlace, type SunMarkProps } from '../weather/SunMark.tsx';
import { rowsOf, WeatherBlock, type WeatherBlockProps, type WeatherCell, type WeatherWires } from '../weather/WeatherBlock.tsx';

export interface Airport {
  end: 'from' | 'to';
  icao: string;
  word: string | null; icon: string | null; age: string | null; ageSaid?: string; none: string | null; sent: string | null; sentAs: string; caution?: string; differs: string | null;
  cells: readonly (Omit<WeatherCell, 'icon'> & { icon?: string; wind?: { toDeg: number; kt: number; gustKt: number | null } })[];
  /** Its clocks, and the weather the forecast has for the landing. */
  times?: WeatherBlockProps['times']; forecast?: string | null;
  picture: Weather;
  /** The one that shows where only one has room. */
  first: boolean;
  city: 'bright' | 'dim' | 'off';
  /** The drawing of its city. */
  drawing: string;
  /** Where on the line its weather is; null: behind the foot. */
  onLine: number | null;
}
export interface Light { mark: { at: number; kind: 'sunset' | 'sunrise'; time: string } | null; stars: number }

/** From this width of the window on both airports have room beside each other in flight: 1,305 px of page beside the places, so the tablet has one. */
const BOTH = '(min-width: 1393px)';
const query = () => window.matchMedia?.(BOTH);
const onSize = (told: () => void) => { const one = query(); one?.addEventListener('change', told); return () => one?.removeEventListener('change', told); };
/** Those that have room now. `ground`: before the flight both stand on their axes, beside every line. On a phone one has the whole width. */
export function useShown(airports: readonly Airport[], ground: boolean): { shown: readonly Airport[]; phone: boolean } {
  const wide = useSyncExternalStore(onSize, () => query()?.matches ?? false), phone = usePhone(), both = !phone && (ground || wide);
  return { shown: useMemo(() => (both ? airports : airports.filter((a) => a.first)), [airports, both]), phone };
}

const sideOf = (a: Airport) => (a.end === 'from' ? 'left' : 'right');

/** What the foot says. `of`: how each airport is told, and what opens its list. `wire`: the row of a value that names none of its own. */
export function Foot({ airports, phone, ground, form = false, crowded = false, modes, wire, wires, event, of }: { airports: readonly Airport[]; phone: boolean; ground: boolean; /** Before the dispatch, where the line has no notes under it. */ form?: boolean; /** Several questions fill the page in flight. */ crowded?: boolean; wire: string; wires?: WeatherWires; modes: Omit<WeatherBlockProps['modes'], 'metar'>; /** What stands above an airport's name: an event there. */ event?: Partial<Record<Airport['end'], ReactNode>>; of: (a: Airport) => Pick<WeatherBlockProps, 'mode' | 'onMode' | 'more'> }) {
  const first = useLevelRows();
  // Before a flight the page is full, and rows that are empty at every airport shown would only make it scroll. Two of them are the room of the notes between the airports.
  const rows = ground ? rowsOf(airports.map((a) => a.cells), form || phone ? 0 : 2) : undefined;
  return <>
    {airports.length === 1 && airports[0].end === 'to' && !phone && <span />}
    {airports.map((a, i) => (
      <WeatherBlock key={a.end} ref={i === 0 ? first : undefined} {...of(a)} modes={{ ...modes, metar: a.sentAs }} name={a.icao} town={form ? a.word : null} word={form ? null : a.word} icon={a.icon ?? undefined} age={a.age} ageSaid={a.ageSaid} none={a.none} metar={a.sent} caution={a.caution} cautionRoom={airports.some((x) => x.caution)} differs={a.differs} times={a.times} forecast={a.forecast} wires={wires} event={event?.[a.end]} room={phone ? undefined : form ? 'form' : crowded && !ground ? 'none' : 'line'} rows={rows}
        cells={a.cells.map(({ wind, ...c }) => ({ wire, ...c, icon: wind ? <WindArrow {...wind} /> : c.icon }))} />
    ))}
  </>;
}

/** Behind the foot: the city, and the weather of an airport the aircraft stands at. `bare`: a picture is behind the page, and no city is drawn over it. */
export const Pictures = ({ airports, phone, still, bare = false }: { airports: readonly Airport[]; phone: boolean; still: boolean; bare?: boolean }): ReactNode => { const move = useWeather(still); return <>
  {!bare && airports.map((a) => <CityBackdrop key={a.end} id={a.drawing} side={phone ? 'left' : sideOf(a)} strength={a.city} />)}
  {airports.map((a) => a.onLine === null && <Conditions key={a.end} {...a.picture} side={phone ? 'left' : sideOf(a)} move={move} />)}
</>; };

/** So far from the edge the middle of a weather stays, so far under the line its foot is, and so high it is: it gets smaller where the line has less room. */
const EDGE = 60, UNDER = 90, TALL = 310;
type Steps = { left: number; right: number; top: number } | null;
/** Half of the words of the sunset. */
const HALF = 46;
/** Under the line: the stars, the sunset, the wind, and the weather at the two ends. */
export function UnderLine({ view: v, steps = null, taken, aircraft, light, winds: blowing, airports, still }: { view: View; steps?: Steps; /** Where the aircraft is drawn: the winds move with it. */ aircraft?: number; taken?: readonly Box[]; light: Light; winds: readonly WindOver[]; airports: readonly Airport[]; still: boolean }) {
  const winds = useQuiet(blowing, still ? 1 / (v.x(1) - v.x(0)) : 0, aircraft), move = useWeather(still), { mark, stars } = light, x = mark ? v.x(mark.at) : 0, at: SunMarkProps['at'] = mark && { x, y: v.y(mark.at) };
  const floor = steps && steps.left < x + HALF && steps.right > x - HALF ? steps.top : undefined, sun = sunPlace({ width: v.width, height: v.height, at, floor, taken });
  return <>
    <SunMark width={v.width} height={v.height} at={at} kind={mark?.kind} time={mark?.time} stars={stars} taken={taken} floor={floor} />
    <WindArrows winds={winds} view={v} taken={sun ? [...(taken ?? []), sun.box] : taken} move={move} />
    {airports.map((a) => a.onLine !== null && <Conditions key={a.end} {...a.picture} at={{ x: Math.min(v.width - EDGE, Math.max(EDGE, v.x(a.onLine))), y: v.y(a.onLine) + UNDER, scale: Math.min(v.small ? 0.7 : 1, Math.max(0.5, (v.y(a.onLine) + UNDER) / TALL)) }} move={move} />)}
  </>;
}
