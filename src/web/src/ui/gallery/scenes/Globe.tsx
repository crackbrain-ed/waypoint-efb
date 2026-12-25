import { useState } from 'react';
import { Icon } from '../../base/Icon.tsx';
import { Globe, type GlobePlace, type GlobeProps } from '../../data/Globe.tsx';
import { apart } from '../apart.ts';
import './Globe.css';

const times = (n: number, what: string) => `${n} ${what}${n === 1 ? '' : 's'}`;
const place = (code: string, lat: number | null, lon: number | null, visits: number, name?: string): GlobePlace => ({ code, lat, lon, visits, name, figure: times(visits, 'visit') });
const route = (a: string, b: string, flights: number) => ({ a, b, flights, figure: times(flights, 'flight') });
const HOME = [place('XEXA', 42.7, 23.4, 12, 'Example Home'), place('XEXB', 50.9, 7.1, 7, 'Example Harbour'), place('XEXC', 50, 8.6, 4), place('XEXE', 25.3, 55.4, 3), place('XEXD', 64, -22.6, 1), place('XEXF', 36.7, -4.5, 1)];
const ROUTES = [route('XEXA', 'XEXB', 12), route('XEXA', 'XEXC', 7), route('XEXA', 'XEXE', 4), route('XEXB', 'XEXD', 2), route('XEXC', 'XEXF', 2)];
/** Twelve in the room of a small country. */
const CLOSE = Array.from({ length: 12 }, (_, i) => place(`XTW${'ABCDEFGHIJKL'[i]}`, 46 + ((i * 5) % 7) * 0.9, 6 + ((i * 3) % 8) * 1.1, 12 - i));

const VIEWS: Record<string, Pick<GlobeProps, 'places' | 'routes' | 'lines' | 'kinds' | 'value' | 'signs' | 'empty'>> = {
  home: { places: HOME, routes: ROUTES, value: 'XEXA' },
  close: { places: CLOSE, routes: CLOSE.slice(1).map((p, i) => route('XTWA', p.code, 12 - i)), value: 'XTWH' },
  opposite: { places: [place('XEXA', 40, 20, 3), place('XEXB', -40, -160, 1)], routes: [route('XEXA', 'XEXB', 2)], value: 'XEXA' },
  one: { places: [place('XEXA', -33.9, 151.2, 1), place('XEXG', null, null, 1)], value: 'XEXA' },
  none: { places: [], value: '', empty: 'Your first landing puts an airport here.' },
  events: {
    places: [place('XEXC', 50, 8.6, 0), place('XEXA', 42.7, 23.4, 0), place('XEXB', 54, -3, 0), place('XEXD', 64, -22.6, 0), place('XEXF', 36.7, -4.5, 0), place('XEXE', 25.3, 55.4, 0)].map((p) => ({ ...p, figure: 'Event' })),
    kinds: [{ code: 'XEXC', kind: 'focus' }, { code: 'XEXD', kind: 'tour' }, { code: 'XEXF', kind: 'event' }, { code: 'XEXB', kind: 'network' }],
    lines: [{ a: 'XEXC', b: 'XEXA', figure: 'Focus airport' }, { a: 'XEXB', b: 'XEXE', dash: true, figure: 'Example Crossing' }], value: 'XEXC',
    signs: { airport: 'an airport of an event', focus: 'focus airport', event: 'Example Air event', tour: 'tour', network: 'event of the network', dash: 'its route' },
  },
};
export const views = Object.keys(VIEWS);
/** One globe at each size is the same drawing: the phone's is kept, all are measured. */
export const kept: [number, number][] = [[390, 844]];
export const stillAlike = true;
const head = ['Airport or route', 'How often'] as const, press = { turn: 'example', larger: 'example', smaller: 'example' };

export default function Scene({ view = 'home' }: { view?: string }) {
  const shown = VIEWS[view], [value, setValue] = useState(shown.value), [asked, setAsked] = useState(0), chosen = shown.places.find((p) => p.code === value);
  const said = chosen ? `${chosen.code}: ${[chosen.figure, ...(shown.routes ?? []).filter((r) => r.a === value || r.b === value).slice(0, 4).map((r) => `${r.figure} with ${r.a === value ? r.b : r.a}`)].join(', ')}.` : '';
  return (
    <div className="g-globe">
      <Globe {...shown} value={value} asked={asked} head={head} press={press} said={said} onChoose={setValue} label="A globe with your airports and the routes between them" larger="Closer" smaller="Further away"
        keys="Drag it or use the arrow keys to turn it, plus and minus to make it larger or smaller." />
      {view !== 'close' && (
        <ul>
          {shown.places.map((p) => (
            <li className="g-globe__row" key={p.code}>
              <button type="button" aria-pressed={p.code === value} onClick={() => { setValue(p.code); setAsked(asked + 1); }}><b>{p.code}</b></button>
              <span>{p.figure}</span>
              <button type="button" aria-label={`Open ${p.code}`}><Icon name="chevron-right" /></button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

export function check(view = 'home'): string[] {
  const wrong = apart(), globe = document.querySelector('.wl-globe__sight');
  if (!globe) return view === 'none' ? wrong : ['no globe is drawn'];
  const points = [...globe.querySelectorAll('.wl-globe__place')], names = [...globe.querySelectorAll('text')], chosen = VIEWS[view].value;
  if (points.length !== { home: 6, close: 12, opposite: 1, one: 1, events: 6 }[view]) wrong.push(`${points.length} airports are drawn`);
  if (!names.some((n) => n.textContent === chosen)) wrong.push('the chosen airport has no name');
  if (view === 'home' && names.length < 5) wrong.push(`only ${names.length} names`);
  const beside = [...points, ...document.querySelectorAll('.wl-globe__button')];
  for (const name of names) {
    const a = name.getBoundingClientRect();
    if (name.textContent !== chosen && beside.some((p) => { const b = p.getBoundingClientRect(); return Math.min(a.right, b.right) - Math.max(a.left, b.left) > 1 && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > 5; })) wrong.push(`"${name.textContent}" stands on a point or a button`);
  }
  // What is cut away can't be measured: a press just beside the drawing must not meet the globe.
  const room = document.querySelector('svg.wl-chart')!.getBoundingClientRect();
  if (document.elementFromPoint(room.left + room.width / 2, room.bottom + 2)?.closest('.wl-globe__sight')) wrong.push('the globe goes on under its room');
  const place = document.querySelector('.wl-chart__place')!;
  if (getComputedStyle(place).touchAction !== 'none') wrong.push('a finger on the globe moves the page');
  return wrong;
}
