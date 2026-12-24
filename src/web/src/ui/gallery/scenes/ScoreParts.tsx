import { ScoreParts } from '../../data/ScoreParts.tsx';
import { State } from '../State.tsx';

const method = { text: 'How scored', press: 'example', onPress: () => {} }, head = ['Part', 'Points', 'Why'] as const;
const part = (name: string, points: string | null, max: number, why?: string) => ({ id: name, name, points, of: `of ${max}`, why });
const PARTS = [part('Touchdown', '38', 40), part('Stable', '30', 30), part('Speed', '14', 15), part('Bank', '10', 15, '6 degrees over the threshold.'), part('Centreline', null, 10, 'Left out: no runway data.')];

export default function Scene() {
  return (
    <div className="g-states">
      <State name="scored, with a part left out"><div style={{ width: '100%' }}><ScoreParts title="Landing score" number={{ figure: '92', of: 'of 100' }} notes={['From 4 of 5 parts. Gusts to 24 kt.']} head={head} parts={PARTS} method={method} /></div></State>
      <State name="no score: the parts alone"><div style={{ width: '100%' }}><ScoreParts title="Flight score" notes={['No score yet: too few parts were measured.']} head={head} parts={[part('Flew the plan', '18', 20), part('A part with a name that is much longer than those of the others', null, 20, "Left out: wayPoint can't read this flight's plan now, and the times were not recorded.")]} method={method} /></div></State>
    </div>
  );
}

export function check(): string[] {
  const parts = [...document.querySelectorAll('.wl-score-parts__part')];
  return [...parts.filter((p) => p.scrollWidth > p.clientWidth + 1).map((p) => `"${p.textContent}" is wider than its list`), ...parts.filter((p) => !p.children[1]).map((p) => `"${p.textContent}" has no points and no reason`),
    ...parts.filter((p) => p.children[0].getBoundingClientRect().width < 120).map((p) => `the name of "${p.textContent}" has no room`)];
}
