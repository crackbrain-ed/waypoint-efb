import { AppStrip, type StripState } from '../../data/AppStrip.tsx';
import { State } from '../State.tsx';

const states = { notRunning: 'not running', running: 'running', failed: 'failed', unknown: 'not known' };
const apps = (...all: StripState[]) => all.map((state, i) => ({ id: `${i}`, name: `Example App ${i + 1}`, icon: (window.wlAppIcons ?? [])[i], state }));
const up = Array<StripState>(4).fill('running'), down = Array<StripState>(4).fill('notRunning');

export default function Scene() {
  return (
    <div className="g-states">
      <State name="before they start"><AppStrip apps={apps(...down)} states={states} /></State>
      <State name="running"><AppStrip apps={apps(...up)} states={states} /></State>
      <State name="one has failed"><AppStrip apps={apps('running', 'failed', 'running', 'running')} states={states} /></State>
      <State name="nobody can tell of one"><AppStrip apps={apps('running', 'unknown', 'running', 'running')} states={states} /></State>
      <State name="more than six"><AppStrip apps={apps(...up, ...up)} states={states} /></State>
      <State name="the eighth of eight has failed"><AppStrip apps={apps(...up, 'running', 'running', 'running', 'failed')} states={states} /></State>
      <State name="more have failed than there is room for"><AppStrip apps={apps(...Array<StripState>(8).fill('failed'))} states={states} /></State>
      <State name="while they start: the small steps stand there"><AppStrip apps={apps(...down)} states={states} starting /></State>
    </div>
  );
}

/** At most six signs, a failed one always among them, and a phone shows a strip only when one has failed. */
export function check(): string[] {
  const wrong: string[] = [], phone = innerWidth <= 700, strips = [...document.querySelectorAll<HTMLElement>('.wl-app-strip')];
  if (strips.length !== 7) wrong.push(`${strips.length} strips`);
  for (const strip of strips) {
    if (strip.querySelectorAll('svg').length > 6) wrong.push('more than six signs');
    if (strip.checkVisibility() !== (!phone || strip.dataset.failed === 'true')) wrong.push('a strip is there when it should not be, or the other way round');
    if (strip.dataset.failed === 'true' && !strip.querySelector('svg[data-state="failed"]')) wrong.push('the failed app is not among those shown');
  }
  const under = (state: string) => ['::before', '::after'].map((mark) => { const at = getComputedStyle(document.querySelector(`.wl-app-strip__app[data-state="${state}"]`)!, mark); return at.content === 'none' ? 'nothing' : at.width; }).join();
  if (new Set(['notRunning', 'running', 'failed', 'unknown'].map(under)).size !== 4) wrong.push('two states differ by their colour only');
  return wrong;
}
