import { SunMark, type SunMarkProps } from '../../weather/SunMark.tsx';
import { STAGES } from '../flight.ts';
import { InBand } from '../line.tsx';
import { Sky, type Light } from '../weather.tsx';

const LOOKS: Record<string, { lights: [Light, Light, Light]; mark?: [number, SunMarkProps['kind'], string]; stars?: number }> = {
  sunset: { lights: ['low', 'horizon', 'nautical'], mark: [6.9, 'sunset', 'Sunset 10:21Z'], stars: 0.2 },
  sunrise: { lights: ['nautical', 'horizon', 'low'], mark: [6.9, 'sunrise', 'Sunrise 04:52Z'], stars: 0.2 },
  night: { lights: ['night', 'night', 'night'], stars: 1 },
};
/** The sun goes down or comes up during the flight, and a night with neither. */
export const views = Object.keys(LOOKS);

export default function Scene({ view = 'sunset' }: { view?: string }) {
  const { lights, mark, stars } = LOOKS[view];
  return (
    <div className="g-sky">
      <Sky lights={lights} />
      <div className="g-over">
        <InBand {...STAGES.cruise}>{(v) => <SunMark width={v.width} height={v.height} at={mark && { x: v.x(mark[0]), y: v.y(mark[0]) }} kind={mark?.[1]} time={mark?.[2]} stars={stars} />}</InBand>
      </div>
    </div>
  );
}

export function check(view = 'sunset'): string[] {
  const wrong: string[] = [], text = document.querySelector('.wl-sun-mark__time')?.textContent;
  if (text !== LOOKS[view].mark?.[2]) wrong.push(`the mark says ${text}`);
  return wrong;
}
