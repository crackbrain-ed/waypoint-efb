import points from '../../../../../../../design-system/line/landmarks.json';
import { useEffect, useReducer, type ReactNode } from 'react';
import { Button } from '../../../base/Button.tsx';
import { LeadValue } from '../../../base/LeadValue.tsx';
import { Sentence } from '../../../base/Sentence.tsx';
import { AppShell, type Stage } from '../../../shell/AppShell.tsx';
import { Header } from '../../../shell/Header.tsx';
import { NavRail } from '../../../shell/NavRail.tsx';
import { Between } from '../../../weather/Between.tsx';
import { CityBackdrop } from '../../../weather/CityBackdrop.tsx';
import { Conditions } from '../../../weather/Conditions.tsx';
import { RouteArc } from '../../../line/LineActivity.tsx';
import { PLACES } from '../../frame.ts';
import { STAGES } from '../../flight.ts';
import { InPage } from '../../line.tsx';
import { AIRLINER } from '../../plane.ts';
import evening from '../../pictures/evening.svg?no-inline';
import { Block, CONDITIONS, DRY, measureFoot, other, RAIN, Sky, type Airport, type Light } from '../../weather.tsx';

// The two airports in the foot of a whole page before the flight: their weather, their cities and the way between them.
const press = { press: 'example', onPress: () => {} }, clear = other(RAIN, {}, 'clear', 'weather-sun', 'over 10 km', 'clear');
const FOGGY = other(DRY, CONDITIONS['Fog, overcast at 200 ft'], 'fog', 'weather-fog', '600 m', 'overcast, 200 ft'), STORM = other(RAIN, CONDITIONS['Thunderstorm, heavy rain'], 'thunderstorm, rain', 'weather-storm', '3 km', 'overcast, 2,500 ft');
const SNOW = other(DRY, CONDITIONS['Heavy snow'], 'heavy snow', 'weather-snow', '800 m', 'overcast, 1,200 ft'), CLOUDY = other(RAIN, CONDITIONS['Few at 1,500, broken at 9,000 ft'], 'cloudy', 'cloud', 'over 10 km', 'broken, 9,000 ft');
const none = (a: Airport): Airport => ({ ...a, weather: {}, block: { ...a.block, word: null, icon: undefined, cells: [], metar: null, none: 'No weather report' } });
const old = (a: Airport): Airport => ({ ...a, weather: {}, block: { ...a.block, word: null, icon: undefined, age: '2 h old', cells: a.block.cells.filter((c) => !c.key.endsWith('atis')).map((c) => ({ ...c, muted: undefined })) } });
const long = (a: Airport): Airport => ({ ...a, block: { ...a.block, name: `${a.block.name} Example City International`, cells: a.block.cells.map((c) => (c.key.endsWith('atis') ? { ...c, text: 'ATIS L', mark: 'new' } : c)) } });

interface Look { lights: [Light, Light, Light]; from: Airport; to?: Airport; route?: number; stand?: boolean; picture?: boolean; mode?: 'metar' }
const LOOKS: Record<string, Look> = {
  ready: { lights: ['low', 'horizon', 'nautical'], from: DRY, to: RAIN }, first: { lights: ['day', 'day', 'day'], from: DRY }, planned: { lights: ['nautical', 'horizon', 'low'], from: DRY, to: clear, route: 1 },
  stand: { lights: ['nautical', 'horizon', 'low'], from: SNOW, to: CLOUDY, stand: true }, fog: { lights: ['twilight', 'horizon', 'low'], from: FOGGY, to: STORM }, night: { lights: ['night', 'night', 'night'], from: FOGGY, to: STORM },
  long: { lights: ['day', 'day', 'day'], from: long(DRY), to: long(RAIN) }, sent: { lights: ['day', 'day', 'day'], from: SNOW, to: STORM, mode: 'metar' }, none: { lights: ['day', 'low', 'horizon'], from: none(DRY), to: old(RAIN) }, picture: { lights: ['day', 'day', 'day'], from: DRY, to: RAIN, picture: true },
};
export const views = Object.keys(LOOKS);
export const kept: [number, number][] = [[1392, 814], [390, 844]];
export const sizes: [number, number][] = [[1920, 1080], [2000, 1100]];

const drawings = ({ from, to, route, picture }: Look, one: boolean): ReactNode => <>
  {([['left', from], ['right', one ? undefined : to]] as const).map(([side, a]) => a && <CityBackdrop key={side} id={a.city} side={side} strength={picture ? 'off' : 'dim'} />)}
  {!!route && <RouteArc share={route} drawing={AIRLINER} />}
  {([['left', from], ['right', one ? undefined : to]] as const).map(([side, a]) => a && <Conditions key={side} {...a.weather} side={side} move />)}
</>;

export default function Scene({ view = 'ready' }: { view?: string }) {
  const [, again] = useReducer((n: number) => n + 1, 0);
  useEffect(() => { addEventListener('resize', again); return () => removeEventListener('resize', again); }, []);
  const look = LOOKS[view], { from, to, lights, stand, picture, mode } = look, one = innerWidth <= 700;
  const stage: Stage = {
    before: !stand, values: <LeadValue word wire="example" figure={to ? 'XEXA to XEXB' : 'XEXA to'} />, sentence: <Sentence>{stand ? 'Ready for the pushback.' : to ? 'Ready.' : 'Hi, where do you want to go today?'}</Sentence>,
    actions: to && <Button icon="play" {...press}>{stand ? 'Start' : 'Dispatch'}</Button>, line: <InPage {...STAGES[stand ? 'stand' : 'ready']} />,
    foot: <><Block of={from} mode={mode} />{!one && to && <Block of={to} mode={mode} />}</>, between: to && <Between nm="190 NM" time="about 0:40 h" />, pictures: drawings(look, one),
  };
  const nav = <NavRail places={PLACES} value="fly" onPick={() => {}} press="example" label="Places" mark="wayPoint" more={{ text: 'More', ...press }} />;
  return (
    <AppShell place="pc" nav={nav} header={<Header callsign="XAMPLE1" route={<><b>XEXA</b> to <b>XEXB</b></>} meta="Example Air, XTWN" clock="09:50Z" />} stage={stage}
      sky={picture ? <Sky lights={lights} picture={evening} veil={0.93} /> : <Sky lights={lights} />} />
  );
}

export function check(view = 'ready'): string[] {
  const { from, to, picture } = LOOKS[view], at = (a?: Airport) => (points as unknown as Record<string, { x: number }>)[a?.city ?? 'airfield'].x, wrong = measureFoot({ left: at(from), right: at(to) });
  if (picture && document.querySelector('.wl-city-backdrop use')) wrong.push('a city is drawn over a picture');
  const main = document.querySelector('main')!;
  if (main.scrollHeight > main.clientHeight) wrong.push(`${main.scrollHeight - main.clientHeight} px are cut off`);
  // Only the ground behind everything has a ground.
  for (const e of document.querySelectorAll('.wl-app-shell__nav, .wl-app-shell__main, .wl-app-shell__main *')) if (!e.closest('button, .wl-choice') && getComputedStyle(e).backgroundColor !== 'rgba(0, 0, 0, 0)' && e.getBoundingClientRect().width > 200) wrong.push(`${e.className} has a ground of its own`);
  return wrong;
}
