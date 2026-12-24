import { useState, type ReactNode } from 'react';
import { SkyGround } from '../../shell/SkyGround.tsx';
import evening from '../pictures/evening.svg?no-inline';
import { LIGHTS, Sky, type Light } from '../weather.tsx';

/** The six heights of the sun, a sunset across the page, no sky, and a picture under the sky. */
export const views = [...LIGHTS, 'across', 'flat', 'picture', 'tint', 'gone'];
export const kept: [number, number][] = [[1392, 814], [390, 844]];
export const smooth = [...LIGHTS, 'across', 'flat'];

const SKIES: Record<string, () => ReactNode> = {
  across: () => <Sky lights={['low', 'horizon', 'nautical']} />, flat: () => <SkyGround />,
  picture: () => <Sky lights={['day']} picture={evening} veil={0.45} />, tint: () => <Sky lights={['day']} picture={evening} veil={0.45} tint={[24, 74, 52]} />,
  gone: () => <Sky lights={['low', 'horizon', 'nautical']} picture="/no-such-picture" veil={0.45} />,
};

export default function Scene({ view = 'night' }: { view?: string }) {
  const [sky] = useState(() => SKIES[view]?.() ?? <Sky lights={[view as Light]} />);
  return <div style={{ position: 'relative', height: '100vh' }}>{sky}</div>;
}

export function check(view = 'night'): string[] {
  const at = document.querySelector<HTMLElement>('.wl-sky-ground')!, box = at.getBoundingClientRect(), sky = getComputedStyle(at.querySelector('.wl-sky-ground__sky')!).backgroundImage, wrong: string[] = [];
  if (box.width !== innerWidth || box.height !== innerHeight) wrong.push('the sky does not fill the window');
  if (view === 'flat' ? sky !== 'none' : innerWidth <= 700 ? sky !== 'none' : !sky.includes('gradient')) wrong.push(`the sky is ${sky}`);
  if (view === 'gone' && at.querySelector('img')) wrong.push('a picture that is not there is still asked for');
  return wrong;
}
