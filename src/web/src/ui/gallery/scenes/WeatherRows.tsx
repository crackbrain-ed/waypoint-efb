import { Foot, useShown, type Airport } from '../../lib/airports.tsx';
import { DRY, MODES, rowsLevel, wordsCut } from '../weather.tsx';

// The longest words the rows of the two airports get, beside an airport with short ones: in flight, and before the flight in rows as few as there are.
type Cells = Airport['cells'];
const cells = (visibility: string, cloud: string, then?: string): Cells => [
  { key: 'x.wind', label: 'Wind', text: '290° 12 kt, gusts 22, crosswind 9', wind: { toDeg: 110, kt: 12, gustKt: 22 } }, { key: 'x.visibility', icon: 'eye', label: 'Visibility', text: visibility }, { key: 'x.cloud', icon: 'cloud', label: 'Cloud', text: cloud, then },
  { key: 'x.qnh', icon: 'gauge', text: 'QNH 1012, TL 70' }, { key: 'x.atis', icon: 'radio', text: 'ATIS K', mark: 'new' }, { key: 'x.runway', icon: 'runway', label: 'Runway', text: '34, ILS' },
];
const plain = { age: null, none: null, sent: 'XEXA 100950Z 29012G22KT 9999 CLR 07/05 Q1012', sentAs: 'METAR', differs: null, picture: {}, city: 'off', drawing: 'airfield', onLine: null } as const;
const short: Omit<Airport, 'end' | 'first'> = { ...plain, icao: 'XEXA', word: 'dry', icon: 'weather-sun', cells: cells('over 10 km', 'clear'), times: DRY.block.times };
const long: Omit<Airport, 'end' | 'first'> = {
  ...plain, icao: 'XEXB', word: 'thunderstorm with heavy rain', icon: 'weather-storm', forecast: 'then thunderstorms', caution: 'Wind shear reported: runways 16L, 16R and 25', cells: cells('over 10 km', 'scattered, 4,500 ft', 'then broken, 1,400'),
  times: { kind: 'about', local: { time: '11:39', word: 'local' }, zulu: '10:39Z', note: 'landing, sun going down', said: 'about 11:39 local, 10:39 UTC, landing, sun going down' },
};
/** On a phone the long one stands there alone. */
const VIEWS: Record<string, readonly Airport[]> = { arrival: [{ ...short, end: 'from', first: false }, { ...long, end: 'to', first: true }], departure: [{ ...long, end: 'from', first: true }, { ...short, end: 'to', first: false }] };
export const views = Object.keys(VIEWS);
export const sizes: [number, number][] = [[360, 740], [1393, 800]];
export const kept: [number, number][] = [[360, 740], [390, 844], [1024, 768], [1393, 800]];

export default function Scene({ view = 'arrival' }: { view?: string }) {
  const { shown, phone } = useShown(VIEWS[view], true);
  return <div className="wl-app-shell__foot"><div className="wl-app-shell__airports"><Foot airports={shown} phone={phone} ground={view === 'departure'} wire="example" modes={MODES} of={() => ({ mode: 'brief', onMode: () => {} })} /></div></div>;
}

export const check = () => [...wordsCut(), ...rowsLevel()];
