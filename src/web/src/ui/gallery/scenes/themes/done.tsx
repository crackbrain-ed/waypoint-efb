import { Button } from '../../../base/Button.tsx';
import { LeadValue } from '../../../base/LeadValue.tsx';
import { Sentence } from '../../../base/Sentence.tsx';
import { Value } from '../../../base/Value.tsx';
import { ValueGrid } from '../../../base/ValueGrid.tsx';
import { light } from '../../air.tsx';
import { landing } from '../../before.tsx';
import { STAGES } from '../../flight.ts';
import { InPage } from '../../line.tsx';
import { checkStage, keptOf, Page, press, timeOf, TIMES } from '../../page.tsx';

/** After the flight: the landing, the whole flight as one line, and the report on its way. */
export const views: string[] = TIMES;
export const kept = keptOf();

export default function Scene({ view }: { view?: string }) {
  const time = timeOf(view);
  return (
    <Page time={time} clock="10:43Z" net={['offline', 'Was online']} stage={() => ({
      values: (
        <ValueGrid lead={<LeadValue wire="land" label="Landing" figure="1.24" unit="G, 150 ft/min" />}>
          <Value wire="stable" label="Stable at" figure="1,000" unit="ft" /><Value wire="air" label="In the air" figure="0:32" unit="h" /><Value wire="block" label="Block time" figure="0:40" unit="h" /><Value wire="report" label="Report" figure="Sending" />
        </ValueGrid>
      ),
      sentence: <Sentence>Good landing, on time. Next time, start down 4 min earlier.</Sentence>, actions: <Button kind="quiet" icon="route-plane" {...press}>Fly on from here</Button>,
      line: <InPage {...STAGES.done}>{light(time, landing(time), false)}</InPage>,
    })} />
  );
}
export const check = checkStage, stillElsewhere = true;
