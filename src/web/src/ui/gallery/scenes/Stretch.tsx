import { track, type View } from '../../line/geometry.ts';
import { Stretch } from '../../line/Stretch.tsx';
import '../line.css';
import { State } from '../State.tsx';

const flat = { width: 300, x: (at: number) => at * 300, y: () => 44 } as unknown as View;
const word = (text: string) => ({ x: 150, y: 24, text, anchor: 'middle' as const });
/** The looks of the line, each with its second sign: thick or thin, solid or dotted, and a word where it is drawn on the line. */
const LOOKS = [['flown', 'flown'], ['away', 'flown offline', 'offline'], ['ahead', 'ahead, ATC online there'], ['none', 'ahead, no ATC online there'], ['unknown', 'ahead, not known']];

export default function Scene() {
  return (
    <div className="g-states g-small">
      {(['turbulence', 'storms'] as const).map((kind) => <State key={kind} name={kind}><svg width="300" height="60"><path className="wl-line__path wl-line__path--ahead" d="M0 44H300" /><Stretch kind={kind} path={track(flat, 0.3, 0.7, true)} words={word(kind)} /></svg></State>)}
      {LOOKS.map(([look, name, said]) => (
        <State key={look} name={name}>
          <svg width="300" height="60"><path className={`wl-line__path wl-line__path--${look}`} d="M4 44H296" />{look === 'away' ? <Stretch kind="offline" words={word(said)} /> : said && <text className="wl-line__word" x="150" y="24">{said}</text>}</svg>
        </State>
      ))}
    </div>
  );
}
