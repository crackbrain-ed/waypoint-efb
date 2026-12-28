import { Stamps } from '../../data/Stamps.tsx';
import { stamps } from '../recorded.ts';
import { State } from '../State.tsx';

export const kept: [number, number][] = [[1392, 814], [390, 844]];

export default function Scene() {
  return (
    <div style={{ display: 'grid', gap: 24, maxWidth: 740, padding: '16px 24px' }}>
      <State name="the newest and home, two in a row on a phone"><div style={{ width: '100%' }}><Stamps stamps={stamps} empty="" press="example" onOpen={() => {}} /></div></State>
      <State name="two, one with long words"><div style={{ width: '100%' }}><Stamps stamps={[{ ...stamps[3], text: 'Home, 12 visits since you started' }, stamps[2]]} empty="" /></div></State>
      <State name="none"><Stamps stamps={[]} empty="Your first landing at an airport puts a stamp here." /></State>
    </div>
  );
}

export function check(): string[] {
  const wrong: string[] = [], [list] = document.querySelectorAll('.wl-stamps'), all = [...list.children], tops = new Set(all.map((s) => Math.round(s.getBoundingClientRect().top))).size;
  if (all.length !== stamps.length || !all.every((s) => s.checkVisibility() && s.getBoundingClientRect().right <= innerWidth)) wrong.push('a stamp is not shown');
  if (!all.at(-1)!.textContent!.endsWith('home')) wrong.push('home does not stand last');
  if (tops !== (innerWidth <= 700 ? 2 : 1)) wrong.push(`${tops} rows`);
  return wrong;
}
