import { Stamps } from '../../data/Stamps.tsx';
import { stamps } from '../recorded.ts';
import { State } from '../State.tsx';

export const kept: [number, number][] = [[390, 844]];

export default function Scene() {
  return (
    <div style={{ display: 'grid', gap: 24, maxWidth: 740, padding: '16px 24px' }}>
      <State name="the newest five, three on a phone"><div style={{ width: '100%' }}><Stamps stamps={stamps} empty="" /></div></State>
      <State name="two, one with long words"><div style={{ width: '100%' }}><Stamps stamps={[{ ...stamps[1], text: 'Home, 12 visits since you started' }, stamps[3]]} empty="" /></div></State>
      <State name="none"><Stamps stamps={[]} empty="Your first landing at an airport puts a stamp here." /></State>
    </div>
  );
}

export function check(): string[] {
  const seen = [...document.querySelectorAll('.wl-stamps')].map((list) => [...list.children].filter((s) => s.checkVisibility()).length), wanted = innerWidth <= 700 ? 3 : 5;
  return seen[0] === wanted ? [] : [`${seen[0]} stamps are shown, not ${wanted}`];
}
