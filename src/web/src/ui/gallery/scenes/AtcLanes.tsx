import { AtcLanes, type AtcLane, type AtcState } from '../../data/AtcLanes.tsx';
import { apart } from '../apart.ts';
import { State } from '../State.tsx';

const WORDS = { label: 'Where ATC was online', ends: ['take-off', 'landing'], head: ['Flight', 'ATC online', 'None online', 'Not known'], signs: { online: 'ATC online where you were', noneSeen: 'none online', unknown: 'not known' }, empty: 'No flight yet.' } as const;
const lane = (i: number, parts: [AtcState, number][]): AtcLane => {
  const all = parts.reduce((n, [, m]) => n + m, 0), long = (state: AtcState) => `${parts.filter(([s]) => s === state).reduce((n, [, m]) => n + m, 0)} min`; let at = 0;
  return { id: `f${i}`, name: `${9 - i} Jan, XEX${'ABC'[i % 3]} to XEX${'BCA'[i % 3]}`, short: `${9 - i} Jan`, spans: parts.map(([state, m]) => ({ state, from: at / all, to: (at += m) / all })), cells: [long('online'), long('noneSeen'), long('unknown')] };
};
const all = [lane(0, [['online', 27], ['noneSeen', 37], ['online', 37]]), lane(1, [['unknown', 8], ['online', 60], ['noneSeen', 30]]), lane(2, [['noneSeen', 100]]), lane(3, [['unknown', 100]]), lane(4, [['online', 100]]), lane(5, [['noneSeen', 60], ['online', 1], ['noneSeen', 39]]), lane(6, [['unknown', 0.1], ['online', 99.8], ['unknown', 0.1]])];
const SHOWN: [name: string, lanes: AtcLane[]][] = [['all three, alone and beside each other', all], ['one flight', all.slice(0, 1)], ['none', []]];
export const stillAlike = true;
export const kept: [number, number][] = [[1280, 800], [390, 844]];

export default function Scene() {
  return <div style={{ maxWidth: 1160, padding: '8px 18px' }}>{SHOWN.map(([name, lanes]) => <State name={name} key={name}><div style={{ width: '100%' }}><AtcLanes {...WORDS} lanes={lanes} /></div></State>)}</div>;
}

/** Every stretch is drawn, and between the name and the edge. */
export function check(): string[] {
  const wrong = apart(), stretches = [...document.querySelectorAll('svg.wl-chart [data-lane] :is(rect, path)')], wanted = SHOWN.flatMap(([, lanes]) => lanes).reduce((n, l) => n + l.spans.length, 0);
  if (stretches.length !== wanted) wrong.push(`${stretches.length} stretches, not ${wanted}`);
  for (const s of stretches) { const at = s.getBoundingClientRect(), name = s.parentElement!.querySelector('text')!.getBoundingClientRect(), room = s.closest('svg')!.getBoundingClientRect(); if (at.left < name.right || at.right > room.right + 1) wrong.push('a stretch stands on its name or outside'); if (s.matches('.wl-atc-lanes__unknown') && at.width < 3 && at.height < 16) wrong.push('a box of what is not known is too narrow to be seen'); }
  // Each lane from its first span to its last: every span starts and ends at its own share.
  const lanes = SHOWN.flatMap(([, all]) => all);
  document.querySelectorAll('svg.wl-chart [data-lane]').forEach((g, i) => {
    const svg = g.closest('svg')!.getBoundingClientRect(), left = Math.min(...[...g.closest('svg')!.querySelectorAll('[data-lane] :is(rect, path)')].map((s) => s.getBoundingClientRect().left)), wide = svg.right - left;
    g.querySelectorAll(':is(rect, path)').forEach((s, j) => { const at = s.getBoundingClientRect(), { from, to } = lanes[i].spans[j]; if (Math.abs(at.left - left - from * wide) > 1.1 || Math.abs(at.right - left - to * wide) > 1.1) wrong.push(`${lanes[i].name}: a stretch is not at its place`); });
  });
  return wrong;
}
