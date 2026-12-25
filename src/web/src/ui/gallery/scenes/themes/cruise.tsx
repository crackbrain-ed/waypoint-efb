import { Button } from '../../../base/Button.tsx';
import { LeadValue } from '../../../base/LeadValue.tsx';
import { Sentence } from '../../../base/Sentence.tsx';
import { Value } from '../../../base/Value.tsx';
import { ValueGrid } from '../../../base/ValueGrid.tsx';
import { call, ground, light } from '../../air.tsx';
import { landing } from '../../before.tsx';
import { STAGES } from '../../flight.ts';
import { InPage } from '../../line.tsx';
import { checkStage, keptOf, Page, press, timeOf, TIMES } from '../../page.tsx';

/** Cruise with everything at once: a warning ahead, who is online and who is not, seven values and the frequency. */
export const views: string[] = TIMES;
export const kept = keptOf({ day: [[1280, 800]], night: [[1280, 800]] });

export default function Scene({ view }: { view?: string }) {
  const time = timeOf(view), arrival = landing(time);
  return (
    <Page time={time} clock="10:22Z" net={['online', 'Online']} outs stage={() => ({
      values: (
        <ValueGrid lead={<LeadValue wire="togo" label="To go" figure="104" unit="nm" />}>
          <Value wire="level" label="Level" tag={{ text: 'STD' }} figure="FL250" /><Value wire="ias" label="IAS" figure="280" unit="kt, M .70" /><Value wire="gs" label="Ground speed" figure="442" unit="kt" />
          <Value wire="wind" label="Wind" figure="30" unit="kt" toDeg={356} /><Value wire="fuel" label="Fuel" figure="3,180" unit="kg" /><Value wire="eta" label="Landing" figure="10:39" unit="Z" />
        </ValueGrid>
      ),
      sentence: <Sentence tone="caution" icon="turbulence">Severe turbulence near XAAAC in about 5 min.</Sentence>,
      ...call('atc-control', 'Example Control, likely', '126.700', { figure: '124.200', icon: 'atc-approach', text: 'XEXB Approach, 14 min' }),
      actions: <Button kind="quiet" icon="coffee" {...press}>Step away</Button>, line: <InPage {...STAGES.cruise}>{light(time, arrival)}</InPage>, foot: ground(arrival, 'right'),
    })} />
  );
}
export const check = checkStage;
