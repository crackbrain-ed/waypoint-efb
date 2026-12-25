import { useEffect, useReducer } from 'react';
import { LeadValue } from '../../../base/LeadValue.tsx';
import { Sentence } from '../../../base/Sentence.tsx';
import { Value } from '../../../base/Value.tsx';
import { ValueGrid } from '../../../base/ValueGrid.tsx';
import type { LineStretch, View } from '../../../line/geometry.ts';
import { WindArrow } from '../../../line/WindArrow.tsx';
import { AppShell } from '../../../shell/AppShell.tsx';
import { Header } from '../../../shell/Header.tsx';
import { NavRail } from '../../../shell/NavRail.tsx';
import { Conditions } from '../../../weather/Conditions.tsx';
import { SunMark } from '../../../weather/SunMark.tsx';
import { STAGES } from '../../flight.ts';
import { PLACES } from '../../frame.ts';
import { InPage } from '../../line.tsx';
import { Block, CONDITIONS, other, RAIN, Sky, type Light } from '../../weather.tsx';

// The sky, the wind and the weather in flight, under the line and behind every word. The arrows over the aircraft are measured, those ahead are the plan's.
const STORM = other(RAIN, CONDITIONS['Thunderstorm, heavy rain'], 'thunderstorm, rain', 'weather-storm', '3 km', 'overcast, 2,500 ft'), FOGGY = other(RAIN, { ...CONDITIONS['Fog, overcast at 200 ft'], precip: { kind: 'rain', strength: 'plain' } }, 'fog, rain', 'weather-fog', '600 m', 'overcast, 200 ft');
const storms: LineStretch = { from: 7.2, to: 7.9, kind: 'storms' }, near: LineStretch = { from: 10.2, to: 11.1, kind: 'turbulence' };
interface Look { stage: string; lights: [Light, Light, Light]; at: typeof RAIN; stretch?: LineStretch; sun?: number; stars: number; sentence: string; caution?: boolean; old?: boolean }
const LOOKS: Record<string, Look> = {
  sunset: { stage: 'cruise', lights: ['low', 'horizon', 'nautical'], at: RAIN, sun: 5.1, stars: 0.3, sentence: 'Severe turbulence near XAAAC in about 5 min.', caution: true },
  day: { stage: 'cruise', lights: ['day', 'day', 'day'], at: RAIN, stars: 0, sentence: 'Severe turbulence near XAAAC in about 5 min.', caution: true },
  storms: { stage: 'offline', lights: ['night', 'night', 'night'], at: STORM, stretch: storms, stars: 1, sentence: 'Storms near XAAAC in about 5 min.', caution: true },
  rough: { stage: 'descent', lights: ['nautical', 'nautical', 'night'], at: FOGGY, stretch: near, stars: 0.6, sentence: 'Moderate turbulence on the approach.', caution: true },
  old: { stage: 'cruise', lights: ['day', 'day', 'day'], at: RAIN, stars: 0, old: true, sentence: 'Sim not connected.' },
};
export const views = Object.keys(LOOKS);
export const kept: [number, number][] = [[1392, 814], [390, 844]];

/** The most arrows in one sky. */
const ARROWS = 8;
/** The light, the wind and the weather under the line. The arrows stand in a band so `high`, and there is none where it has no height. */
export function Behind({ view: v, look: { at, sun, stars, old }, move = true, high = 44, floor }: { view: View; look: Pick<Look, 'at' | 'sun' | 'stars' | 'old'>; move?: boolean; high?: number; floor?: number }) {
  const landing = v.x(11.5), arrows = high < 0 ? 0 : v.small ? ARROWS / 2 : ARROWS;
  return <>
    <SunMark width={v.width} height={v.height} at={sun === undefined ? null : { x: v.x(sun), y: v.y(sun) }} kind="sunset" time="Sunset 10:21Z" floor={floor} stars={stars} />
    {Array.from({ length: arrows }, (_, i) => { const x = ((i + 0.6) / arrows) * v.width, ahead = x > v.width / 2; return <WindArrow key={i} sky={{ x, y: 18 + ((i * 0.618) % 1) * high, nth: i }} toDeg={ahead ? 80 : 96} kt={ahead ? 22 : 34} plan={ahead} old={old && !ahead} move={move} />; })}
    <Conditions {...at.weather} at={{ x: Math.min(landing, v.width - 60), y: v.y(11.5) + 90, scale: v.small ? 0.7 : 1 }} move={move} />
  </>;
}

export default function Scene({ view = 'sunset' }: { view?: string }) {
  const [, again] = useReducer((n: number) => n + 1, 0);
  useEffect(() => { addEventListener('resize', again); return () => removeEventListener('resize', again); }, []);
  const look = LOOKS[view], stage = STAGES[look.stage], model = look.stretch ? { ...stage.model, stretches: [...stage.model.stretches.filter((s) => s.kind !== 'storms' && s.kind !== 'turbulence'), look.stretch] } : stage.model;
  const values = <ValueGrid lead={<LeadValue wire="a" label="To go" figure="104" unit="nm" />}><Value wire="b" label="Level" figure="FL250" /><Value wire="c" label="Wind" figure="30" unit="kt" /><Value wire="d" label="Landing" figure="10:39" unit="Z" /></ValueGrid>;
  const nav = <NavRail places={PLACES} value="fly" onPick={() => {}} press="example" label="Places" mark="wayPoint" more={{ text: 'More', press: 'example', onPress: () => {} }} />;
  return (
    <AppShell place="pc" nav={nav} header={<Header callsign="XAMPLE1" route={<><b>XEXA</b> to <b>XEXB</b></>} meta="Example Air, XTWN" clock="10:22Z" />} sky={<Sky lights={look.lights} />} stage={{
      values, sentence: <Sentence tone={look.caution ? 'caution' : 'plain'} icon={!look.caution ? 'plug' : look.stretch?.kind === 'storms' ? 'weather-storm' : 'turbulence'}>{look.sentence}</Sentence>,
      line: <InPage {...stage} model={model}>{(v) => <Behind view={v} look={look} />}</InPage>, foot: <>{innerWidth > 700 && <span />}<Block of={look.at} columns={2} /></>,
    }} />
  );
}

/** What warns is drawn after the weather, so it lies over it. */
export function check(view = 'sunset'): string[] {
  const wrong: string[] = [], weather = document.querySelector('.wl-line .wl-conditions'), path = document.querySelector('.wl-stretch__path');
  if (!weather) wrong.push('no weather is drawn');
  if (LOOKS[view].stretch || LOOKS[view].stage === 'cruise') {
    if (!path) wrong.push('the stretch is not drawn');
    const said = [...document.querySelectorAll('.wl-stretch text')];
    if (!said.length) wrong.push('the stretch has no word');
    for (const over of [path, ...said]) if (over && weather && !(weather.compareDocumentPosition(over) & Node.DOCUMENT_POSITION_FOLLOWING)) wrong.push('the weather lies over the stretch or its word');
  }
  const moving = document.querySelectorAll('.wl-line .wl-conditions > g, .wl-line .wl-wind-arrow__body').length;
  if (moving > 4 + ARROWS) wrong.push(`${moving} parts move`);
  return wrong;
}
