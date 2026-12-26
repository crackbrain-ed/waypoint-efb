import { useState } from 'react';
import { AppRows, type ListedApp } from '../../data/AppRows.tsx';
import { State } from '../State.tsx';

const signs = () => (window.wlAppIcons ?? []);
const list = (): ListedApp[] => [
  { id: 'sim', icon: signs()[0], name: 'Example Sim', on: true }, { id: 'weather', icon: signs()[1], name: 'Example Weather', on: true, state: { text: 'Not signed in', tone: 'caution' } }, { id: 'tracker', icon: signs()[2], name: 'Example Tracker', on: true, state: { text: 'Starts with the sim' } },
  { id: 'loader', icon: signs()[3], name: 'Example Loader', on: false, state: { text: 'Not found', tone: 'caution' } }, { id: 'own', name: 'An app of your own', on: false }, { id: 'client', icon: signs()[4], name: 'Example Client', on: false, link: { text: 'Plugin off', press: 'example', onPress: () => {} } },
];
const LONG: ListedApp[] = [
  { id: 'a', name: 'Example Extended Ground Service Tracker and Loader', on: true, state: { text: 'Not signed in, and it closed by itself the last time', tone: 'caution' } },
  { id: 'b', name: 'UnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbroken', on: true, state: { text: 'UnbrokenUnbrokenUnbrokenUnbrokenUnbroken' }, busy: true }, { id: 'c', name: 'Example', on: false },
];

const PARTS: ListedApp[] = [
  { id: 'a', name: 'Example Weather', part: 'Before the sim', on: true, open: false, way: { earlier: null, later: 'Example Weather after the sim' } },
  { id: 'b', name: 'Example Loader', part: 'The sim', on: false, word: 'With the sim', open: true, more: <p>What can be set for it.</p>, way: null },
  { id: 'c', name: 'Example Tracker', part: 'After the sim', on: true, open: false, notes: ['Still open: it has a flight.'], way: { earlier: 'Example Tracker before the sim', later: 'Example Tracker later' } },
  { id: 'd', name: 'Example Client', on: false, state: { text: 'plugin off' }, link: { text: 'Plugins', press: 'example', onPress: () => {} }, way: { earlier: 'Example Client earlier', later: null } },
];

export const views = ['order', 'plain', 'long', 'device', 'moved', 'parts'];
/** The third app goes earlier twice: its button is at the end of the way then, and the one beside it has the focus. */
export const keys = { moved: [...Array(6).fill('Tab'), 'Enter', 'Enter'] };

export default function Scene({ view = 'order' }: { view?: string }) {
  const [apps, setApps] = useState(view === 'long' ? LONG : view === 'parts' ? PARTS : list);
  const move = (id: string, by: -1 | 1) => setApps((all) => { const at = all.findIndex((a) => a.id === id), to = [...all]; to.splice(at + by, 0, ...to.splice(at, 1)); return to; });
  return (
    <div style={{ maxWidth: 720, padding: 24 }}>
      <State name={view === 'device' ? 'on a device: read only' : view === 'plain' ? 'without an order' : 'in the order they start'}>
        <div style={{ width: '100%' }}>
          <AppRows apps={apps} press="example" opens={view === 'parts' ? { press: 'example', onOpen: (id, open) => setApps((all) => all.map((a) => (a.id === id ? { ...a, open } : a))) } : undefined} switchName={(app) => `Start ${app}`} onSwitch={(id, on) => setApps((all) => all.map((a) => (a.id === id ? { ...a, on } : a)))}
            order={view === 'plain' ? undefined : { onMove: move, press: { earlier: 'example', later: 'example' }, earlier: (app) => `${app} earlier`, later: (app) => `${app} later` }} readOnly={view === 'device' ? { on: 'On', off: 'Off' } : undefined} />
        </div>
      </State>
    </div>
  );
}

/** The switches stand in one line, a caution has its sign beside its word, and nothing leaves its row. */
export function check(view = 'order'): string[] {
  const wrong: string[] = [], ends = new Set([...document.querySelectorAll('.wl-switch')].map((s) => Math.round(s.getBoundingClientRect().right)));
  if (ends.size > 1) wrong.push(`the switches end at ${[...ends].join(', ')}`);
  for (const row of document.querySelectorAll('.wl-app-rows__app')) if (row.scrollWidth > row.clientWidth + 1) wrong.push(`"${row.textContent}" is wider than the list`);
  for (const state of document.querySelectorAll('[data-tone="caution"]')) if (!state.querySelector('svg') || !state.textContent) wrong.push('a caution has no sign or no word');
  if (view === 'device' && document.querySelector('button')) wrong.push('a device has a press');
  if (view === 'moved' && document.activeElement?.getAttribute('aria-label') !== 'Example Tracker later') wrong.push(`the focus is at "${document.activeElement?.getAttribute('aria-label')}"`);
  return wrong;
}
