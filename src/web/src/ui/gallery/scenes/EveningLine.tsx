import { EveningLine, type EveningLineProps } from '../../data/EveningLine.tsx';
import { apart } from '../apart.ts';
import { EVENING, evening } from '../recorded.ts';
import { State } from '../State.tsx';

const short = evening.map((p) => ({ ...p, minutes: 1, figure: '1 min' })), long = ['Waiting for the flight plan', 'Not told apart', 'Your own time'].map((word, i) => ({ ...evening[i], word, minutes: 3 + i * 5, figure: `${3 + i * 5} min`, kind: (['tool', 'unknown', 'pilot'] as const)[i] }));
const SHOWN: [name: string, more: Pick<EveningLineProps, 'pieces' | 'marks'>][] = [
  ['the last evening', { pieces: evening }],
  ['six short pieces and a long one', { pieces: [...short, { ...evening[5], minutes: 34, figure: '34 min' }] }],
  ['the words of the kinds, and two new plans', { pieces: long, marks: [{ at: 5, word: 'New plan', figure: 'after 5 min' }, { at: 14, word: 'New plan', figure: 'after 14 min' }] }],
  ['one piece, and a new plan after off blocks', { pieces: [{ ...evening[5], minutes: 18, figure: '18 min' }], marks: [{ at: 26, word: 'New plan', figure: 'after 26 min' }] }],
  ['none', { pieces: [] }],
];
export const stillAlike = true;
export const kept: [number, number][] = [[1392, 814], [390, 844]];

export default function Scene() {
  return <div style={{ display: 'grid', gap: 4, padding: '4px 24px' }}>{SHOWN.map(([name, more]) => <State name={name} key={name}><div style={{ width: '100%' }}><EveningLine {...EVENING} {...more} /></div></State>)}</div>;
}

export function check(): string[] {
  const wrong = apart(), charts = [...document.querySelectorAll('svg.wl-chart')];
  charts.forEach((chart, i) => {
    const { pieces } = SHOWN[i][1], count = (what: string) => chart.querySelectorAll(what).length;
    if (count('.wl-evening-line__piece') !== pieces.length) wrong.push(`${count('.wl-evening-line__piece')} pieces, not ${pieces.length}`);
    if (count('.wl-evening-line__word') + chart.parentElement!.parentElement!.querySelectorAll('.wl-evening-line__rest li').length !== pieces.length) wrong.push('a piece has its word neither in the line nor under it');
    if (innerWidth > 700 && i !== 1 && count('.wl-evening-line__word') !== pieces.length) wrong.push(`${count('.wl-evening-line__word')} words for ${pieces.length} pieces`);
    if (!count('.wl-evening-line__word')) wrong.push('no word at all');
  });
  return wrong;
}
