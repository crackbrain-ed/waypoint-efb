// What the four scenes before a flight share: the form, the two airports in the foot, and what is behind them.
import type { ReactNode } from 'react';
import { Value } from '../base/Value.tsx';
import { LeadValue } from '../base/LeadValue.tsx';
import { ValueGrid } from '../base/ValueGrid.tsx';
import { SelectBox, type SelectBoxProps } from '../form/SelectBox.tsx';
import { SetBy } from '../form/SetBy.tsx';
import { RouteArc } from '../line/LineActivity.tsx';
import type { Stage } from '../shell/AppShell.tsx';
import { Between } from '../weather/Between.tsx';
import { CityBackdrop } from '../weather/CityBackdrop.tsx';
import { Conditions } from '../weather/Conditions.tsx';
import { isPhone, LIST, none, type Time } from './page.tsx';
import { AIRLINER } from './plane.ts';
import { Block, DRY, RAIN, type Airport } from './weather.tsx';

const box = (label: string, value: SelectBoxProps['value'], more: Partial<SelectBoxProps> = {}) => <SelectBox label={label} value={value} placeholder="Choose" options={[]} words={LIST} press="example" onPick={none} {...more} />;
/** The boxes of the form. Without a flight its box asks for one. */
export const Boxes = ({ flight }: { flight?: string }) => <>
  {box('Fly with', { text: 'Example Air' }, { icon: 'ticket' })}
  {box('Flight', flight ? { text: flight } : undefined, { need: !flight })}
  {box('Aircraft', { text: 'XX-AAA', second: 'XTWN' })}
  {box('Off blocks', { text: '10:03', unit: 'Z' })}
  {box('Network', { text: 'Online' }, { icon: 'globe' })}
</>;
export const SetFor = ({ flight = false }: { flight?: boolean }) => (
  <div style={{ gridColumn: '1 / -1' }}><SetBy by="Set by Example Air:" facts={flight ? [{ value: '142 passengers' }, { value: 'FL250' }, { word: 'alternate', value: 'XEXC' }] : []} events={flight ? 'Event at XEXB, 2 more' : 'Events'} press="example" onEvents={none} /></div>
);

/** The landing as light as the sky says. */
export const landing = (time: Time): Airport => ({ ...RAIN, block: { ...RAIN.block, times: { ...RAIN.block.times!, note: time === 'day' ? 'landing' : 'landing, dark' } } });

/** The foot with one airport or both, their cities, and how much of the way between them is drawn. */
export function foot(time: Time, both: boolean, route = 0): Pick<Stage, 'foot' | 'between' | 'pictures'> {
  const one = isPhone(), shown: ['left' | 'right', Airport][] = both && !one ? [['left', DRY], ['right', landing(time)]] : [['left', DRY]];
  const each = (draw: (side: 'left' | 'right', a: Airport) => ReactNode) => shown.map(([side, a]) => draw(side, a));
  return {
    foot: each((side, a) => <Block key={side} of={a} />), between: both && <Between nm="190 nm" time="about 0:40 h" />,
    pictures: <>{each((side, a) => <CityBackdrop key={side} id={a.city} side={side} strength="dim" />)}{route > 0 && <RouteArc share={route} drawing={AIRLINER} />}{each((side, a) => <Conditions key={side} {...a.weather} side={side} />)}</>,
  };
}

/** What wayPoint is doing, with the flight beside it. */
export const AtWork = ({ word }: { word: string }) => (
  <ValueGrid lead={<LeadValue word wire="step" figure={word} />}><Value wire="dep" label="Off blocks" figure="10:03" unit="Z" /><Value wire="type" label="Aircraft" figure="XTWN" /><Value wire="net" label="Network" figure="Online" /></ValueGrid>
);

