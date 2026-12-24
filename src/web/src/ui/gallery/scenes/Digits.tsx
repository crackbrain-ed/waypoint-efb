import { Digits } from '../../base/Digits.tsx';
import { State } from '../State.tsx';

const Big = ({ text, still }: { text: string; still?: boolean }) => <span className="wl-value"><span className="wl-value__figure"><Digits text={text} still={still} /></span></span>;

export default function Scene() {
  return (
    <div className="g-states">
      <State name="a number, a level, a time"><div className="g-row"><Big text="0123456789" /><Big text="5,900" /><Big text="FL250" /><Big text="10:39" /></div></State>
      <State name="with a word before it"><Big text="about 10:39" /></State>
      <State name="an old reading: no reel"><div className="g-row"><Big text="0123456789" still /><Big text="5,900" still /></div></State>
      <State name="in a line of text"><p>Block fuel <Digits text="5,900" /> kg</p></State>
    </div>
  );
}

/** Each figure stands in its cell, the same with a reel and without one. */
export function check(): string[] {
  const wrong: string[] = [], figures = [...document.querySelectorAll('.wl-digits')].map((d) => d.getBoundingClientRect());
  if (figures[0].width !== figures[5].width || figures[0].height !== figures[5].height) wrong.push('an old reading takes another place than a fresh one');
  for (const cell of document.querySelectorAll('.wl-digits__cell')) {
    const at = cell.getBoundingClientRect(), text = cell.closest('.wl-digits')!.firstElementChild!.textContent!;
    const seen = [...cell.querySelectorAll('.wl-digits__figure')].filter((f) => Math.abs(f.getBoundingClientRect().top - at.top) < 0.5);
    if (seen.length !== 1 || !text.includes(seen[0].textContent!)) wrong.push(`a cell of ${text} shows ${seen.map((f) => f.textContent).join() || 'nothing'}`);
  }
  return wrong;
}
