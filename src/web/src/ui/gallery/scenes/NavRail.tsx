import { useState } from 'react';
import { NavRail } from '../../shell/NavRail.tsx';
import { State } from '../State.tsx';

const places = [{ id: 'fly', name: 'Fly', icon: 'flight' }, { id: 'flows', name: 'Flows', icon: 'flows' }, { id: 'logbook', name: 'Logbook', icon: 'logbook' }, { id: 'settings', name: 'Settings', icon: 'settings' }];

function Rail({ at }: { at: string }) {
  const [value, setValue] = useState(at);
  return <NavRail places={places} value={value} onPick={setValue} press="example" label="Places" mark="wayPoint" more={{ text: 'More', press: 'example', onPress: () => {} }} />;
}

export const views = ['states', 'focus'];
export const keys = { focus: ['Tab', 'Tab'] };

export default function Scene({ view }: { view?: string }) {
  if (view === 'focus') return <div className="g-states"><State name="reached by the keyboard"><Rail at="fly" /></State></div>;
  return (
    <div className="g-states">
      <State name="Fly"><Rail at="fly" /></State>
      <State name="Settings"><Rail at="settings" /></State>
    </div>
  );
}

/** The place shown has bold words and a stroke, the others have neither; the mark is drawn without today's sprite. */
export function check(): string[] {
  const wrong: string[] = [];
  for (const place of document.querySelectorAll<HTMLElement>('.wl-nav-rail__place')) {
    const here = place.getAttribute('aria-current') === 'page', stroke = getComputedStyle(place, '::before');
    const [thin, long] = [parseFloat(stroke.width), parseFloat(stroke.height)].sort((a, b) => a - b);
    if ((getComputedStyle(place).fontWeight === '700') !== here) wrong.push(`"${place.textContent}": not told by its weight`);
    if (here ? !(thin === 4 && long >= 30) : stroke.content !== 'none') wrong.push(`"${place.textContent}": not told by its stroke`);
  }
  const more = document.querySelector('.wl-nav-rail__more')!.getBoundingClientRect();
  if (more.width > 0 !== innerWidth <= 700) wrong.push('More belongs to the bar of a phone and to no other');
  if (document.getElementById('wp-mark')) wrong.push("today's sprite is on the page");
  for (const mark of document.querySelectorAll('.wl-nav-rail__mark')) {
    if (innerWidth > 700 && mark.getBoundingClientRect().width !== 30) wrong.push('the mark is not 30 px wide');
    if (mark.querySelector('use')) wrong.push('the mark comes from a sprite');
  }
  return wrong;
}
