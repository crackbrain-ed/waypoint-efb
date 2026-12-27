import { useState } from 'react';
import { PointField, type FieldPoint } from '../../data/PointField.tsx';
import { apart } from '../apart.ts';
import { field, FIELD, FIELDS } from '../measures.ts';
import { State } from '../State.tsx';

const VIEWS: Record<string, [name: string, points: readonly FieldPoint[], first?: string][]> = {
  twenty: [['the last landings, the newest chosen', FIELDS, ''], ['an older one chosen', FIELDS, 'f6'],],
  still: [['nothing to choose', FIELDS]],
  far: [['some beyond the drawing, some without their second value', [...FIELDS.slice(0, 6), field(6, 52, 20), field(7, 8, 160), field(8, 44, 130), field(9, 3, 170), field(10, 17, null), field(11, 6, null), field(12, 22, 60)], '']],
  few: [['one', FIELDS.slice(-1)], ['three on one place', [0, 1, 2].map((i) => field(i, 8, 10)), 'f1']],
  none: [['none', []]],
};
export const views = Object.keys(VIEWS), stillAlike = true;
export const kept: [number, number][] = [[1280, 800], [390, 844]];

function Drawn({ points, first }: { points: readonly FieldPoint[]; first?: string }) {
  const [value, setValue] = useState(first ?? '');
  return <div style={{ width: '100%' }}><PointField {...FIELD} points={points} pick={first === undefined ? undefined : { value, press: 'example', onPick: setValue, onOpen: () => {}, open: { text: 'Open this flight', press: 'example' } }} /></div>;
}
export default function Scene({ view = 'twenty' }: { view?: string }) {
  return <div style={{ maxWidth: 1160, padding: '8px 18px' }}>{VIEWS[view].map(([name, points, first]) => <State name={name} key={name}><Drawn points={points} first={first} /></State>)}</div>;
}

/** Every point is drawn, and none lies over a word. */
export function check(view = 'twenty'): string[] {
  const wrong = apart(), points = document.querySelectorAll('svg.wl-chart .wl-chart__dot'), wanted = VIEWS[view].flatMap(([, all]) => all).length;
  if (points.length !== wanted) wrong.push(`${points.length} points, not ${wanted}`);
  if (view === 'far' && document.querySelectorAll('div[data-beyond]').length !== 1) wrong.push('a point beyond the drawing has no words');
  return wrong;
}
