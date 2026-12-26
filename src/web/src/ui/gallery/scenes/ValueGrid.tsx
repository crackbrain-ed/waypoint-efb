import type { ReactNode } from 'react';
import { Button } from '../../base/Button.tsx';
import { LeadValue } from '../../base/LeadValue.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { Value } from '../../base/Value.tsx';
import { ValueGrid } from '../../base/ValueGrid.tsx';
import { valuesCut } from '../stagePage.tsx';
import { Top } from '../Top.tsx';

const press = { press: 'example', onPress: () => {} }, more = { press: 'example.more', open: false, onPress: () => {} };
const std = { text: 'STD' };
const ias = <Value key="ias" wire="x.ias" label="IAS" figure="280" unit="kt, M .70" more={more} />, gs = <Value key="gs" wire="x.gs" label="Ground speed" figure="442" unit="kt" />;
const wind = <Value key="wind" wire="x.wind" label="Wind" figure="30" unit="kt" toDeg={0} />, landing = <Value key="eta" wire="x.eta" label="Landing" figure="about 10:39" unit="Z" />;
const level = <Value key="level" wire="x.level" label="Level" tag={std} figure="FL250" />, fuel = <Value key="fuel" wire="x.fuel" label="Fuel, plan" figure="5,400" unit="kg" />;
const toGo = <LeadValue wire="x.togo" label="To go" figure="104" unit="NM" />;
const station = <Value wire="x.here" call label="Example Control, likely" icon="atc-control" figure="126.700" next={{ figure: '124.200', icon: 'atc-approach', text: 'XEXB Approach, 14 min' }} />;
const turbulence = <Sentence tone="caution" icon="turbulence">Severe turbulence near XAAAC in about 5 min.</Sentence>;
const away = <Button kind="quiet" icon="coffee" {...press}>Step away</Button>, dispatch = <Button icon="play" {...press}>Dispatch</Button>;
const listed = (['level:Level:FL250:', 'ias:IAS:280:kt, M .70', 'gs:Ground speed:442:kt', 'wind:Wind:30:kt', 'fuel:Fuel, plan:5,400:kg']).map((v) => { const [id, label, figure, unit] = v.split(':'); return <Value key={id} wire={`x.${id}`} label={label} figure={figure} unit={unit} tag={id === 'level' ? std : undefined} toDeg={id === 'wind' ? 0 : undefined} more={more} />; });
const landingListed = <Value key="eta" wire="x.eta" label="Landing" figure="about 10:39" unit="Z" more={more} />;
const empty = <Value key="none" wire="x.none" label="Not drawn" figure={null} />;
const before = [
  <Value key="off" wire="x.off" label="Off blocks" figure="10:03" unit="Z" />, <Value key="type" wire="x.type" label="Aircraft" figure="XTWN" />, <Value key="net" wire="x.net" label="Network" figure="Online" />,
];

/** Each as the top of its stage. */
const stages: Record<string, { grid: ReactNode; say: ReactNode; side?: ReactNode }> = {
  cruise: { grid: <ValueGrid lead={toGo}>{[level, ias, gs, wind, fuel, landing]}</ValueGrid>, say: turbulence, side: away },
  // The plan's level under the one flown, an old reading and a missing one keep their figures in line.
  second: {
    grid: (
      <ValueGrid lead={toGo}>
        <Value wire="x.level" label="Level" tag={{ text: 'not read', muted: true }} figure="FL240" under={{ text: 'plan FL250 here' }} more={more} />
        {ias}{gs}{wind}
        <Value wire="x.fuel" label="Fuel" state="sign" sign="no reading" />
        <Value wire="x.eta" label="Landing" figure="about 10:39" unit="Z" old="2 min old" />
      </ValueGrid>
    ),
    say: turbulence, side: away,
  },
  nofuel: { grid: <ValueGrid lead={toGo}>{level}{ias}{gs}{wind}{null}{landing}</ValueGrid>, say: turbulence },
  // Values that draw nothing: six of seven stand in two rows, three of four in one with the large value.
  six: { grid: <ValueGrid lead={toGo}>{[level, ias, empty, gs, wind, fuel, landing]}</ValueGrid>, say: turbulence, side: away },
  three: { grid: <ValueGrid lead={toGo}>{[ias, gs, empty, landing]}</ValueGrid>, say: turbulence, side: away },
  // Every value opens its list, the large one too.
  lists: { grid: <ValueGrid lead={<LeadValue wire="x.togo" label="To go" figure="104" unit="NM" more={more} />}>{listed}{landingListed}</ValueGrid>, say: turbulence, side: away },
  climb: { grid: <ValueGrid lead={<LeadValue wire="x.level" label="Level" tag={std} figure="FL180" under={{ text: 'plan FL190 here' }} />}>{[ias, gs, wind, fuel, landing]}</ValueGrid>, say: <Sentence icon="stage-climb">Top of climb in 6 min.</Sentence> },
  under: { grid: <ValueGrid lead={toGo} under={station}>{[level, ias, gs, wind, fuel, landing]}</ValueGrid>, say: turbulence, side: away },
  seven: { grid: <ValueGrid lead={toGo}>{[level, ias, gs, wind, fuel, landing]}<Value wire="x.squawk" label="Squawk" figure="4521" /></ValueGrid>, say: turbulence, side: away },
  alt: {
    grid: (
      <ValueGrid lead={<LeadValue wire="x.level" label="Level" tag={{ text: 'QNH 1013', tone: 'caution' }} figure="14,000" unit="ft" />}>
        {ias}{gs}{wind}<Value wire="x.vs" label="Climbing" figure="2,100" unit="ft/min" />{fuel}{landing}
      </ValueGrid>
    ),
    say: <Sentence tone="caution" icon="gauge">Set standard. You passed 10,000 ft on QNH.</Sentence>,
  },
  wait: { grid: <ValueGrid lead={<LeadValue wire="x.step" word figure="Planning" />}>{before}</ValueGrid>, say: <Sentence tone="working" icon="route-plane" time="14 s">The plan is being made.</Sentence> },
  // The widest cruise: a wrong setting beside the level, the Mach number, a landing that is an estimate, and each opens its list.
  wide: { grid: <ValueGrid lead={toGo}><Value wire="x.level" label="Level" tag={{ text: 'QNH 1013', tone: 'caution' }} figure="FL250" under={{ text: 'plan FL250 here' }} more={more} />{listed.slice(1)}{landingListed}</ValueGrid>, say: turbulence, side: away },
  // The longest that stand together: a frequency to call as the large one, with what the way back needs, and the climb with its rate.
  call: {
    grid: (
      <ValueGrid lead={<LeadValue wire="x.call" label="Contact on" figure="126.705" more={more} />}>
        <Value wire="x.tod" label="Top of descent" figure="about 10:28" unit="Z" /><Value wire="x.next" label="Next ATC in" figure="about 129" unit="min" more={more} />
        <Value wire="x.level" label="Level" tag={{ text: 'QNH 1013', tone: 'caution' }} figure="FL250" under={{ text: 'plan FL250 here' }} more={more} />
        <Value wire="x.ias" label="IAS" figure="280" unit="kt, M .74" more={more} /><Value wire="x.away" label="Away for" figure="10:03" /><Value wire="x.wind" label="Wind" figure="130" unit="kt" toDeg={0} more={more} />
      </ValueGrid>
    ),
    say: <Sentence tone="turn" icon="headset" tag="Your turn">Agree your return with Example Control first.</Sentence>, side: away,
  },
  rate: {
    grid: (
      <ValueGrid lead={<LeadValue wire="x.level" label="Level" tag={{ text: 'QNH 1013', tone: 'caution' }} figure="14,833" unit="ft" under={{ text: 'plan 12,795 ft here' }} more={more} />}>
        <Value wire="x.ias" label="IAS" figure="288" unit="kt, M .70" more={more} /><Value wire="x.gs" label="Ground speed" figure="1,360" unit="kt" more={more} /><Value wire="x.wind" label="Wind" figure="128" unit="kt" toDeg={0} more={more} />
        <Value wire="x.vs" label="Climbing" figure="12,000" unit="ft/min" more={more} /><Value wire="x.fuel" label="Fuel, plan" figure="115,900" unit="kg" more={more} />{landingListed}
      </ValueGrid>
    ),
    say: <Sentence tone="caution" icon="gauge">Set standard. You passed 10,000 ft on QNH.</Sentence>, side: away,
  },
  // Few, beside a large one with a long unit.
  few: { grid: <ValueGrid lead={<LeadValue wire="x.land" label="Landing" tag={{ text: 'good' }} figure="1.21" unit="G, 150 ft/min" more={more} />}><Value wire="x.air" label="Air time" figure="0:36" unit="h" under={{ text: '1 min over plan', whole: true }} more={more} /><Value wire="x.block" label="Block time" figure="0:44" unit="h" under={{ text: '12 min under plan', whole: true }} more={more} /><Value wire="x.report" label="Report" figure="Marked as sent" more={more} /></ValueGrid>, say: <Sentence>One finding.</Sentence>, side: away },
  ready: { grid: <ValueGrid lead={<LeadValue wire="x.route" word figure="XEXA to XEXB" />}>{before[0]}</ValueGrid>, say: <Sentence>Ready.</Sentence>, side: dispatch },
  longword: { grid: <ValueGrid lead={<LeadValue wire="x.route" word figure="XEXA to XEXB by way of XEXC and XEXD" />}>{before}</ValueGrid>, say: <Sentence>Ready.</Sentence>, side: dispatch },
  plain: { grid: <ValueGrid>{[level, ias, gs, wind, fuel, landing]}</ValueGrid>, say: <Sentence>No large value.</Sentence> },
};

export const views = Object.keys(stages);
/** A value that is not there leaves no gap: the picture of `six` would be that of `cruise`. */
export const kept: Record<string, [number, number][]> = { six: [] };

export default function Scene({ view = 'cruise' }: { view?: string }) {
  const { grid, say, side } = stages[view];
  return <Top side={side}>{grid}{say}</Top>;
}

/** Where the letters of a value stand: a part without a size at the end of its figure or sign. */
function lineOf(item: Element): number {
  const mark = document.createElement('span');
  mark.style.display = 'inline-block';
  item.querySelector('[class$="__figure"], [class$="__sign"]')!.append(mark);
  const at = mark.getBoundingClientRect().bottom;
  mark.remove();
  return at;
}

/** Values side by side stand on one line, beside two rows the large one begins with the first; nothing covers anything. */
export function check(view = 'cruise'): string[] {
  const wrong: string[] = valuesCut(), grid = document.querySelector('.wl-value-grid')!, items = [...grid.children].filter((c) => !c.matches('.wl-value-grid__under'));
  const lead = grid.querySelector('.wl-value-grid__lead'), small = items.filter((i) => i !== lead).map(lineOf), narrow = innerWidth <= 900;
  const perRow = (grid as HTMLElement).dataset.close === 'two' && !narrow ? 2 : lead || narrow ? 3 : 4, rows = Array.from({ length: Math.ceil(small.length / perRow) }, (_, i) => small.slice(i * perRow, (i + 1) * perRow));
  if (lead && !narrow && rows.length < 2) rows[0]?.push(lineOf(lead));
  const [large, first] = [lead, items.find((i) => i !== lead)].map((i) => i?.querySelector('[class$="__name"]')?.getBoundingClientRect().top);
  if (!narrow && rows.length > 1 && large !== undefined && first !== undefined && Math.abs(large - first) > 1) wrong.push(`the large value begins ${large - first} px off the first row`);
  for (const row of rows) if (Math.max(...row) - Math.min(...row) > 1) wrong.push(`values side by side stand on ${row.map((y) => y.toFixed(1)).join(', ')}`);
  // With what is drawn past a box of its own; the reel of a figure is hidden outside its cell.
  const boxes = [...document.querySelectorAll('.wl-value-grid__item, .wl-sentence, .wl-button')].map((e) => {
    const { left, top, bottom, right } = e.getBoundingClientRect();
    const inside = [...e.querySelectorAll('*')].filter((p) => !p.closest('.wl-said, .wl-digits__reel') && !p.closest('svg')?.parentElement?.closest('.wl-value__arrow'));
    return { e, at: { left, top, bottom, right: Math.max(right, ...inside.map((p) => p.getBoundingClientRect().right)) } };
  });
  for (const [i, a] of boxes.entries()) {
    if (a.at.left < 0 || a.at.right > innerWidth || a.at.top < 0) wrong.push(`"${a.e.className}" leaves the window`);
    for (const b of boxes.slice(i + 1)) if (a.at.left < b.at.right - 1 && b.at.left < a.at.right - 1 && a.at.top < b.at.bottom - 1 && b.at.top < a.at.bottom - 1) wrong.push(`in ${view} "${a.e.className}" ${i} lies on "${b.e.className}"`);
  }
  // No label or age is cut, however many tags and arrows stand beside it.
  for (const name of grid.querySelectorAll<HTMLElement>('.wl-value__name, .wl-value__word, .wl-value__unit, .wl-value__sign, .wl-lead-value__name, .wl-lead-value__word')) if (!name.closest('.wl-value-grid__under') && !(view === 'longword' && name.closest('.wl-value-grid__lead')) && name.scrollWidth > name.clientWidth + 1) wrong.push(`"${name.textContent}" is cut`);
  return wrong;
}
