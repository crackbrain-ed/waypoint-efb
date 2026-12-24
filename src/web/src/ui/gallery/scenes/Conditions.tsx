import { Conditions } from '../../weather/Conditions.tsx';
import { shapesOf } from '../../weather/shapes.ts';
import { CONDITIONS, Sky, type Light } from '../weather.tsx';

/** Every condition and the usual pairs, each over its words, on the skies of the night, a sunset and the day. */
export const views = ['night', 'horizon', 'day'];
export const kept: [number, number][] = [[1392, 814], [390, 844]];

export default function Scene({ view = 'night' }: { view?: string }) {
  return (
    <div className="g-sky">
      <Sky lights={[view as Light]} />
      <div className="g-conditions">
        {Object.entries(CONDITIONS).map(([words, weather]) => (
          <section key={words}><div><Conditions {...weather} move /></div><p>{words}</p><p className="g-quiet">Wind 190° 12 kt</p></section>
        ))}
      </div>
    </div>
  );
}

export function check(): string[] {
  const wrong: string[] = [], drawn = [...document.querySelectorAll('.g-conditions .wl-conditions')];
  if (drawn.length !== Object.keys(CONDITIONS).length) wrong.push(`${drawn.length} pictures are drawn`);
  for (const [i, [words, weather]] of Object.entries(CONDITIONS).entries()) if (drawn[i]?.childElementCount !== shapesOf(weather).length) wrong.push(`${words} is not drawn whole`);
  return wrong;
}
