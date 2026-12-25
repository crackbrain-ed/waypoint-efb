// What the four scenes of a flight share: the frequency to call, the light and the wind on the line, one airport in the foot.
import type { ReactNode } from 'react';
import { Value, type ValueProps } from '../base/Value.tsx';
import type { LineProps } from '../line/Line.tsx';
import type { Stage } from '../shell/AppShell.tsx';
import { isPhone, type Time } from './page.tsx';
import { Behind } from './scenes/weather/flight.tsx';
import { Block, DRY, type Airport } from './weather.tsx';

/** The station to call, and the one after it. */
export const call = (icon: string, name: string, figure: string, after: NonNullable<ValueProps['next']>): Pick<Stage, 'atc' | 'next'> => ({ atc: <Value call wire="atc.call" icon={icon} label={name} figure={figure} />, next: <Value wire="atc.next" next={after} /> });

const STARS: Record<Time, number> = { low: 0.3, day: 0, night: 1 };
/** Where the sunset is on the line, and how far its words reach. */
const SUNSET = 5.1, HALF = 46;
/** Under the line: stars at night, the sunset where there is one, the wind above the highest stop's name, and the weather at the landing where it is in view. */
export const light = (time: Time, landing?: Airport): NonNullable<LineProps['children']> => (view, steps) => {
  const x = view.x(SUNSET), floor = steps && steps.left < x + HALF && steps.right > x - HALF ? steps.top : undefined;
  return <Behind view={view} look={{ at: landing ?? DRY, sun: time === 'low' ? SUNSET : undefined, stars: STARS[time] }} move={false} high={Math.min(44, view.y(6) - 52 - 18 - 12)} floor={floor} />;
};

/** One airport: the departure stands at the left, the arrival at the right. What the values say already is left out. */
export const ground = (a: Airport, side: 'left' | 'right', without = ''): ReactNode => (
  <>{side === 'right' && !isPhone() && <span />}<Block of={{ ...a, block: { ...a.block, cells: a.block.cells.filter((c) => !without || !c.key.endsWith(without)) } }} columns={2} /></>
);
