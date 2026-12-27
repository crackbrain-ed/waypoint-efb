import { useState, type ReactNode } from 'react';
import { Button } from '../../base/Button.tsx';
import { Bars } from '../../data/Bars.tsx';
import type { Picked } from '../../data/Chart.tsx';
import { DayGrid } from '../../data/DayGrid.tsx';
import { GateDots } from '../../data/GateDots.tsx';
import { RunwayView } from '../../data/RunwayView.tsx';
import { TrendLine } from '../../data/TrendLine.tsx';
import { apart } from '../apart.ts';
import { GATES, HOURS, landing, LANDINGS, MANY, RUNWAY } from '../measures.ts';
import { landings, LANDINGS as RATE, year } from '../recorded.ts';
import { State } from '../State.tsx';

// The drawings a page lets a pilot pick from: what is picked, its words and the way on right under the drawing.
const open = { text: 'Open this flight', press: 'example' }, flights = (): ReactNode => <Button kind="link" beside press="example" onPress={() => {}}>Show the flights</Button>;
// Held by tsc: the types refuse a page that opens a point without its way on in words, or gives a way on that opens nothing.
type Choice = Pick<Picked, 'value' | 'press' | 'onPick'>;
type Refused<T> = T extends Picked ? never : 'refused';
({ onlyOnOpen: 'refused', onlyOpen: 'refused' }) satisfies { onlyOnOpen: Refused<Choice & { onOpen: (id: string) => void }>; onlyOpen: Refused<Choice & { open: { text: string; press: string } }> };

const DRAWN: Record<string, [name: string, first: string, drawing: (pick: Picked) => ReactNode][]> = {
  runway: [['the one before the newest, by a key', 'f17', (pick) => <RunwayView {...RUNWAY} landings={LANDINGS} pick={pick} />]],
  many: [['300 landings, one in the middle of them', 'f150', (pick) => <RunwayView {...RUNWAY} landings={MANY} pick={pick} />]],
  together: [['one of three on one place', 'f1', (pick) => <RunwayView {...RUNWAY} landings={[0, 1, 2].map((i) => landing(i, 1500, 10, 1.2 + i / 5))} pick={pick} />]],
  flights: [
    ['the gates', 'f14', (pick) => <GateDots {...GATES} pick={pick} />],
    ['one gate alone is as high as a finger needs', 'f14', (pick) => <GateDots {...GATES} rows={GATES.rows.slice(0, 1)} pick={pick} />],
    ['the rate', 'f14', ({ value, press, onPick }) => <TrendLine {...RATE} points={landings} value={value} press={press} onPick={onPick} onOpen={() => {}} open={open} />],
  ],
  days: [
    ['hours, with the flights behind one', 'h7', ({ value, press, onPick }) => <Bars {...HOURS} pick={{ value, press, onPick, way: flights }} />],
    ['days', '', ({ press }) => <DayGrid {...year} label={(days) => `${days} days with a flight or an imported session`} press={press} way={flights} />],
  ],
};
export const views = Object.keys(DRAWN), stillAlike = true;
export const keys = { runway: ['Tab', 'ArrowLeft'] };
export const kept: [number, number][] = [[1280, 800], [390, 844]];

function Drawing({ first, draw }: { first: string; draw: (pick: Picked) => ReactNode }) {
  const [value, setValue] = useState(first);
  return <div style={{ width: '100%' }}>{draw({ value, press: 'example', onPick: setValue, onOpen: () => {}, open })}</div>;
}
export default function Scene({ view = 'runway' }: { view?: string }) {
  return <div style={{ maxWidth: 1160, padding: '8px 18px' }}>{DRAWN[view].map(([name, first, drawing]) => <State name={name} key={name}><Drawing first={first} draw={drawing} /></State>)}</div>;
}

/** Each drawing is one stop as high as a finger needs, with its words and its way on right under it. */
export function check(view = 'runway'): string[] {
  const wrong = apart(), stops = [...document.querySelectorAll<HTMLElement>('[role="slider"]')];
  if (stops.length !== DRAWN[view].length) wrong.push(`${stops.length} drawings can be picked from`);
  for (const stop of stops) {
    const box = stop.getBoundingClientRect(), under = stop.nextElementSibling!, said = under.querySelector('[role="status"]'), way = under.querySelector('button');
    if (box.height < 44) wrong.push(`a drawing is ${box.height} high`);
    if (!said?.textContent || !way || under.getBoundingClientRect().top - box.bottom > 24) wrong.push('the words or the way on do not stand under a drawing');
    if (!said?.textContent!.includes(stop.getAttribute('aria-valuetext')!)) wrong.push('the words are not of the chosen one');
  }
  const rings = document.querySelectorAll('svg.wl-chart .wl-runway-view__newest').length;
  if (rings !== (['runway', 'many', 'together'].includes(view) ? 1 : 0)) wrong.push(`${rings} landings have the line`);
  if (view === 'runway' && stops[0].getAttribute('aria-valuenow') !== `${LANDINGS.length - 1}`) wrong.push('the keys do not reach the drawing');
  return wrong;
}
