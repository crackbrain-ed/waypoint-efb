import { useState } from 'react';
import { Button } from '../../../base/Button.tsx';
import { LeadValue } from '../../../base/LeadValue.tsx';
import { Sentence } from '../../../base/Sentence.tsx';
import { Value } from '../../../base/Value.tsx';
import { ValueGrid } from '../../../base/ValueGrid.tsx';
import { ChartKey } from '../../../data/Chart.tsx';
import { FormTape } from '../../../data/FormTape.tsx';
import { ProfileChart } from '../../../data/ProfileChart.tsx';
import { Progress } from '../../../data/Progress.tsx';
import { ScoreBar, type ScoreBarPart } from '../../../data/ScoreBar.tsx';
import { TrendLine } from '../../../data/TrendLine.tsx';
import { tabId, Tabs } from '../../../form/Tabs.tsx';
import { apart } from '../../apart.ts';
import { checkPage, keptOf, Page, press, timeOf, TIMES } from '../../page.tsx';
import { flight, last20, LAST20 } from '../../recorded.ts';

/** The home page of the Logbook, as far as the library draws it; `down` is its lower part. */
export const views = [...TIMES, 'down'];
export const kept = { ...keptOf(), down: [] };

const TABS = ['Insights', 'Flights', 'You', 'Aircraft', 'Airports', 'Evenings'].map((text) => ({ id: text, text })), POINTS = last20();
const part = (name: string, got: number | null, max: number, why?: string): ScoreBarPart => ({ id: name, name, got, max, points: got === null ? null : `${got}`, of: `of ${max}`, why });
const PARTS = [part('Touchdown', 38, 40), part('Stable', 30, 30), part('Speed', 14, 15), part('Bank', 10, 15), part('Centreline', null, 10, 'no runway data')];
const tape = { scale: { from: 0, to: 1 }, said: 'From your first 10 flights to your last 10' };

const Last = () => <>
  <div className="wl-page-logbook__wide g-page">
    <ValueGrid lead={<LeadValue wire="g" label="Last flight, 10 Jan, XEXB to XEXA" figure="1.24" unit="G, a good landing" />} />
    <Sentence>Soft or good 16 times in a row. That's your longest run.</Sentence>
    <ValueGrid><Value wire="rate" label="Touchdown rate" figure="150" unit="ft/min" /><Value wire="stable" label="Stable" figure="by 1,000 ft" /><Value wire="air" label="In the air" figure="0:36" unit="h" /></ValueGrid>
  </div>
  <div className="wl-page-logbook__narrow"><ScoreBar number={{ figure: '92', of: 'landing score' }} none="No score yet" label="The parts of your landing score" head={['Part', 'Points', 'Why']} parts={PARTS} /></div>
  <div className="wl-page-logbook__all"><ProfileChart {...flight} /></div>
</>;

function Down() {
  const [at, setAt] = useState(POINTS.at(-1)!.id);
  return <>
    <div className="wl-page-logbook__wide g-page__group">
      <TrendLine {...LAST20} points={POINTS} value={at} onPick={setAt} />
      <div className="g-page__side"><Button kind="quiet" {...press}>Open debrief</Button></div>
    </div>
    <div className="wl-page-logbook__narrow g-page__group">
      <ChartKey signs={[{ kind: 'before', text: 'first 10 flights' }, { kind: 'newest', text: 'last 10' }, { kind: 'band', text: 'your aim' }]} />
      <FormTape {...tape} name="Approach" word="Better" first={0.55} last={0.9} aim={{ from: 0.8, to: 1 }}>Stable by 1,000 ft <b>8 of 9</b>, was 6 of 10</FormTape>
      <FormTape {...tape} name="Landing" word="Steadier" first={0.66} last={0.46} aim={{ from: 0.2, to: 0.6 }}>Typically <b>1.27 G</b>, was 1.36</FormTape>
      <FormTape {...tape} name="Air time" word="As usual" quiet first={0.36} last={0.32} aim={{ from: 0.1, to: 0.5 }}>Within <b>2 min</b> of the plan, was 2</FormTape>
      <Progress name="Twenty soft or good in a row" left="4 to go" share={16 / 20} /><Progress name="100 hours" left="8 h to go" share={0.92} />
    </div>
  </>;
}

export default function Scene({ view }: { view?: string }) {
  const [tab, setTab] = useState('Insights');
  return (
    <Page time={timeOf(view)} place="logbook" clock="09:50Z" net={['notYet', 'Not online yet', 'Not online']}>
      <div className="g-page">
        <Tabs tabs={TABS} value={tab} label="Logbook" panel="part" press="example" onPick={setTab} />
        <div className="wl-page-logbook" id="part" role="tabpanel" aria-labelledby={tabId('part', tab)}>{view === 'down' ? <Down /> : <Last />}</div>
      </div>
    </Page>
  );
}
export const check = () => [...checkPage(), ...apart()];
export const stillAlike = true;
