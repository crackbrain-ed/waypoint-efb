import { usePhone } from '../../lib/phone.ts';
import { endOfLine } from '../../line/geometry.ts';
import { STAGES } from '../flight.ts';
import { InBand, measure } from '../line.tsx';

/** The line in the stages of the approved drawing, with the room it has in the page. geometry.test.ts measures the other stages of flight.ts too. */
export const views = ['cruise', 'climb', 'descent', 'ready', 'done', 'plan', 'file', 'sent', 'start', 'conn', 'back', 'away', 'offline', 'nosim'];

export default function Scene({ view = 'cruise' }: { view?: string }) {
  const phone = usePhone(), { model, steps, ...more } = STAGES[view], { nodes, hangs } = endOfLine(model.nodes, phone && view === 'done');
  return <InBand key={view} model={{ ...model, nodes }} steps={steps && view === 'done' ? { ...steps, under: hangs } : steps} {...more} />;
}

export function check(view = 'cruise'): string[] {
  const wrong = measure(), dots = [...document.querySelectorAll('.wl-line__path--none')], { model } = STAGES[view];
  if (dots.length && !document.querySelector('.wl-line')!.textContent!.includes('No ATC online')) wrong.push('the dots stand without their words');
  if (model.stretches.some((s) => s.kind === 'flownOffline') && !document.querySelector('.wl-stretch[data-kind="offline"]')) wrong.push('the part flown offline stands without its word');
  for (const path of dots) {
    const [dot, gap] = getComputedStyle(path).strokeDasharray.split(',').map(parseFloat);
    if (gap < 2 * (dot + 2)) wrong.push(`the gaps are ${gap} px between dots of ${dot + 2}`);
  }
  if (!document.querySelector('.wl-aircraft') && model.aircraft.at >= 0) wrong.push('no aircraft');
  return wrong;
}
