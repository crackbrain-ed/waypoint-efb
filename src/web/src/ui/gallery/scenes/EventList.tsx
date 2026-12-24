import { useState } from 'react';
import { EventList, type ListedEvent } from '../../data/EventList.tsx';

const NAMES: Record<string, string> = { XEXA: 'Example City', XEXB: 'Example Bay', XEXC: 'Example Field with a long name' };
const at = (...codes: string[]) => codes.map((code) => ({ code, name: NAMES[code], label: `${code}, show it on the globe` }));
const ROWS: ListedEvent[] = [
  { id: '1', name: 'Focus airport', when: 'until 31 Jan', note: '50 points more', airports: at('XEXC', 'XEXA', 'XEXB') }, { id: '2', name: 'Example Winter Tour', when: 'until 28 Feb', note: 'Tour, the network is needed', airports: at('XEXA', 'XEXF', 'XEXD'), opens: true },
  { id: '3', name: 'Example Morning', when: 'today, 10:00Z to 13:00Z', note: 'starts in 10 min, on when you land', airports: at('XEXB', 'XEXC'), opens: true }, { id: '4', name: 'Example Crossing', when: 'today, 11:00Z to 15:00Z' },
];
const LONG: ListedEvent[] = [{ id: '1', name: 'An event with a name that is much longer than most of the others and goes on for a while', when: 'today, 10:00Z to 13:00Z', note: 'Event, 150 points more, the network is needed, starts in 1 h 40, elsewhere than on your way', airports: at('XEXA', 'XEXB', 'XEXC', 'XEXD', 'XEXE', 'XEXF'), opens: true }, { id: '2', name: 'UnbrokenUnbrokenUnbrokenUnbrokenUnbroken', when: 'until 28 Feb' }];
export const views = ['states', 'long'];

export default function Scene({ view = 'states' }: { view?: string }) {
  const [picked, setPicked] = useState('XEXB');
  return <div style={{ maxWidth: 560, padding: 24 }}><EventList rows={view === 'long' ? LONG : ROWS} picked={picked} onPick={setPicked} onOpen={() => {}} press={{ airport: 'example', open: 'example' }} /></div>;
}

/** Nothing leaves its row, and no two presses cover each other. */
export function check(): string[] {
  const wrong = [...document.querySelectorAll('.wl-event-list__row')].filter((r) => r.scrollWidth > r.clientWidth + 1).map((r) => `"${r.textContent}" is wider than the list`), all = [...document.querySelectorAll('button')].map((b) => ({ text: b.textContent, at: b.getBoundingClientRect() }));
  for (const [i, a] of all.entries()) for (const b of all.slice(i + 1)) if (Math.min(a.at.right, b.at.right) - Math.max(a.at.left, b.at.left) > 0.5 && Math.min(a.at.bottom, b.at.bottom) - Math.max(a.at.top, b.at.top) > 0.5) wrong.push(`"${a.text}" and "${b.text}" cover each other`);
  for (const name of document.querySelectorAll('.wl-event-list__name')) for (const other of name.parentElement!.querySelectorAll('.wl-event-list__time, .wl-event-list__note')) { const a = name.getBoundingClientRect(), b = other.getBoundingClientRect(); if (Math.min(a.right, b.right) - Math.max(a.left, b.left) > 1 && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > 1) wrong.push(`"${name.textContent}" and "${other.textContent}" cover each other`); }
  const colours = new Set([...document.querySelectorAll('.wl-event-list__place')].map((b) => getComputedStyle(b).color)), lines = new Set([...document.querySelectorAll('.wl-event-list__place')].map((b) => getComputedStyle(b).borderBottomColor));
  if (colours.size !== 1 || lines.size !== 2) wrong.push('the chosen airport does not look as pressable as the others, or not chosen');
  return wrong;
}
