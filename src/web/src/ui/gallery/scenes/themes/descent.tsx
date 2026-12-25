import { LeadValue } from '../../../base/LeadValue.tsx';
import { Sentence } from '../../../base/Sentence.tsx';
import { Value } from '../../../base/Value.tsx';
import { ValueGrid } from '../../../base/ValueGrid.tsx';
import { call, ground, light } from '../../air.tsx';
import { landing } from '../../before.tsx';
import { STAGES } from '../../flight.ts';
import { InPage } from '../../line.tsx';
import { checkStage, keptOf, Page, timeOf, TIMES } from '../../page.tsx';

/** The descent, with rain where it lands. */
export const views: string[] = TIMES;
export const kept = keptOf();

export default function Scene({ view }: { view?: string }) {
  const time = timeOf(view), arrival = landing(time);
  return (
    <Page time={time} clock="10:33Z" net={['online', 'Online']} outs stage={() => ({
      values: (
        <ValueGrid lead={<LeadValue wire="run" label="Runway 34 in" figure="33" unit="nm" />}>
          <Value wire="level" label="Level" tag={{ text: 'STD' }} figure="FL150" /><Value wire="ias" label="IAS" figure="232" unit="kt" /><Value wire="gs" label="Ground speed" figure="307" unit="kt" />
          <Value wire="wind" label="Wind" figure="12" unit="kt" toDeg={130} /><Value wire="vs" label="Descending" figure="1,500" unit="ft/min" /><Value wire="eta" label="Landing" figure="10:39" unit="Z" />
        </ValueGrid>
      ),
      sentence: <Sentence>On the planned descent.</Sentence>, ...call('atc-approach', 'XEXB Approach', '124.200', { figure: '122.100', icon: 'tower', text: 'XEXB Tower, 4 min' }),
      line: <InPage {...STAGES.descent}>{light(time, arrival)}</InPage>, foot: ground(arrival, 'right', 'runway'),
    })} />
  );
}
export const check = checkStage;
