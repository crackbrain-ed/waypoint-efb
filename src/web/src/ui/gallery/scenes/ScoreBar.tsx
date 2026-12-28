import { useState } from 'react';
import { ScoreBar, type ScoreBarPart } from '../../data/ScoreBar.tsx';
import { State } from '../State.tsx';

const part = (name: string, got: number | null, max: number, why?: string): ScoreBarPart => ({ id: name, name, got, max, points: got === null ? null : `${got}`, of: `of ${max}`, why });
const PARTS = [part('Touchdown', 38, 40), part('Stable', 30, 30), part('Speed', 14, 15), part('Bank', 10, 15)];
const frame = { none: 'No score yet', label: 'The parts of your landing score', head: ['Part', 'Points', 'Why'] as const };

export const views = ['shown', 'pressed'];

function Pressed() {
  const [open, setOpen] = useState<string | null>('Speed');
  return (
    <div className="g-states">
      <State name="the parts are pressed, one open"><div style={{ width: '100%', maxWidth: 380 }}><ScoreBar {...frame} number="above" parts={[part('Touchdown', 38, 40, 'A soft landing.'), part('Stable', 30, 30), part('Speed', 14, 15, 'The speed was still changing by 9 kt at 1,000 ft.'), part('Bank', 10, 15), part('Centreline', null, 10, 'Not counted for flights before 1.0.16.')]} pick={{ value: open, press: 'gallery.part', onPick: setOpen }} /></div></State>
    </div>
  );
}

export default function Scene({ view = 'shown' }: { view?: string }) {
  if (view === 'pressed') return <Pressed />;
  return (
    <div className="g-states">
      <State name="scored, a part was not measured"><div style={{ width: '100%', maxWidth: 380 }}><ScoreBar {...frame} number={{ figure: '92', of: 'landing score' }} parts={[...PARTS, part('Centreline', null, 10, 'no runway data')]} /></div></State>
      <State name="no score yet"><div style={{ width: '100%', maxWidth: 380 }}><ScoreBar {...frame} parts={[part('Touchdown', null, 40, 'not recorded'), part('Stable', 30, 30)]} /></div></State>
      <State name="nothing for one part, and long words">
        <div style={{ width: '100%', maxWidth: 380 }}><ScoreBar {...frame} number={{ figure: '40', of: 'landing score' }} parts={[part('Touchdown', 0, 40), part('Bank over the threshold and after it', 10, 15, '6 degrees over the threshold.'), part('Crosswind component', null, 15, 'The wind of the airport was not known at the time of the landing.')]} /></div>
      </State>
    </div>
  );
}

export function check(view = 'shown'): string[] {
  const wrong: string[] = [], [bar] = document.querySelectorAll('.wl-score-bar__bar'), wide = [...bar.children].map((p) => p.getBoundingClientRect().width);
  // As wide as its weight: 40, 30, 15, 15 and 10.
  if ([30, 15, 15, 10].some((max, i) => Math.abs(wide[i + 1] - (wide[0] * max) / 40) > 1)) wrong.push(`the parts are ${wide.map(Math.round).join(', ')} px wide`);
  if (document.querySelectorAll('.wl-score-bar__bar').length !== (view === 'pressed' ? 1 : 2)) wrong.push('a bar without a score');
  for (const row of document.querySelectorAll('.wl-score-parts__part, .wl-score-bar__line')) if (row.scrollWidth > row.clientWidth + 1) wrong.push(`"${row.textContent}" is wider than its list`);
  return wrong;
}
