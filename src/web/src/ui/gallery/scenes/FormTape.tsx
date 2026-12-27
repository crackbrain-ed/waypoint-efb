import type { ReactNode } from 'react';
import { ChartKey } from '../../data/Chart.tsx';
import { FormTape } from '../../data/FormTape.tsx';
import { State } from '../State.tsx';

const share = { from: 0, to: 1 };
const tape = (name: string, word: string | undefined, first: number | undefined, last: number | null, from: number, to: number, figures: ReactNode, more = {}) => ({ name, word, first, last, aim: { from, to }, scale: share, said: `${name}: from your first 10 flights to your last 10`, children: figures, ...more });
const FULL = [
  tape('Approach', 'Better', 0.55, 0.9, 0.8, 1, <>Stable by 1,000 ft <b>8 of 9</b>, was 6 of 10</>), tape('Touchdown', 'Steadier', 0.66, 0.46, 0.2, 0.6, <>Typically <b>1.27 G</b>, was 1.36. 185 ft/min, was 240</>),
  tape('Descent', 'Closer', 0.78, 0.3, 0.1, 0.4, <>Starts <b>3 NM</b> from the plan, was 9</>), tape('Air time', 'As usual', 0.32, 0.32, 0.1, 0.5, <>Within <b>2 min</b> of the plan, was 2</>, { quiet: true }),
];
const OTHERS = [
  tape('Touchdown', undefined, undefined, 0.46, 0.2, 0.6, <>Typically <b>1.27 G</b> over your last 10</>), tape('Descent', 'Less steady lately', 0.3, 0.98, 0.1, 0.4, <>Starts <b>14 NM</b> from the plan, was 3</>, { quiet: true }),
  tape('Evening', undefined, undefined, null, 0.2, 0.55, <>Not recorded</>), tape('A habit with a name that is much longer than those of the others', 'Quicker than it ever was', 0, 1, 0, 0.3, <><b>24 min</b> from the press on Dispatch to off blocks, was 34 over the first ten evenings that were recorded</>),
];

export const views = ['full', 'others'];

export default function Scene({ view = 'full' }: { view?: string }) {
  return (
    <div style={{ maxWidth: 560, padding: 24 }}>
      <State name={view === 'full' ? 'the first ten, the last ten and the aim' : 'no first ten; away from the aim; not recorded; long words at the ends of the tape'}>
        <div style={{ display: 'grid', gap: 14, width: '100%' }}>
          <ChartKey signs={[{ kind: 'before', text: 'first 10 flights' }, { kind: 'newest', text: 'last 10' }, { kind: 'band', text: 'your aim' }]} />
          {(view === 'full' ? FULL : OTHERS).map((t) => <FormTape {...t} key={t.name} />)}
        </div>
      </State>
    </div>
  );
}

export function check(view = 'full'): string[] {
  const wrong: string[] = [], tapes = document.querySelectorAll('.wl-form-tape__tape'), firsts = document.querySelectorAll('.wl-form-tape__point:not(.wl-form-tape__point--last)').length;
  if (tapes.length !== (view === 'full' ? 4 : 3) || firsts !== (view === 'full' ? 4 : 2)) wrong.push(`${tapes.length} tapes with ${firsts} first points`);
  for (const one of document.querySelectorAll('.wl-form-tape')) if (one.scrollWidth > one.clientWidth + 6) wrong.push(`"${one.textContent}" is wider than its place`);
  return wrong;
}
