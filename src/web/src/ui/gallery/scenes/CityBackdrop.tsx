import points from '../../../../../../design-system/line/landmarks.json';
import { CityBackdrop } from '../../weather/CityBackdrop.tsx';
import { Sky } from '../weather.tsx';

const CITIES = Object.entries(points).filter((e): e is [string, { x: number; y: number }] => typeof e[1] !== 'string');
/** Every drawing at both sides, its landmark on the axis; then brighter, as after landing. */
export const views = ['dim', 'bright'];
export const kept: [number, number][] = [[1392, 814], [390, 844]];

export default function Scene({ view = 'dim' }: { view?: string }) {
  return (
    <div className="g-sky">
      <Sky lights={['low', 'horizon', 'nautical']} />
      <div className="g-cities">
        {CITIES.map(([id]) => <div key={id}><CityBackdrop id={id} side="left" strength={view as 'dim' | 'bright'} />{innerWidth > 700 && <CityBackdrop id={id} side="right" strength={view as 'dim' | 'bright'} />}</div>)}
      </div>
    </div>
  );
}

export function check(): string[] {
  const wrong: string[] = [], one = innerWidth <= 700, axis = parseFloat(getComputedStyle(document.documentElement).getPropertyValue('--wl-size-axis'));
  document.querySelectorAll('.g-cities > div').forEach((row, i) => {
    const [id, { x }] = CITIES[i];
    for (const city of row.querySelectorAll('.wl-city-backdrop')) {
      const { left, width } = city.getBoundingClientRect(), at = left + (width * x) / 400, want = city.getAttribute('data-side') === 'left' ? axis + (one ? 0 : 88) : innerWidth - axis;
      if (!width) wrong.push(`${id} is not drawn`); else if (Math.abs(at - want) > 2) wrong.push(`${id} stands ${Math.round(at - want)} px off its axis`);
    }
  });
  return wrong;
}
