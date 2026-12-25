import { Button } from '../../../base/Button.tsx';
import { LeadValue } from '../../../base/LeadValue.tsx';
import { Sentence } from '../../../base/Sentence.tsx';
import { ValueGrid } from '../../../base/ValueGrid.tsx';
import { Boxes, foot, SetFor } from '../../before.tsx';
import { STAGES } from '../../flight.ts';
import { InPage } from '../../line.tsx';
import { checkStage, keptOf, Page, press, timeOf, TIMES } from '../../page.tsx';

/** A flight is chosen: everything is set, and one press starts it all. */
export const views: string[] = TIMES;
export const kept = keptOf();

export default function Scene({ view }: { view?: string }) {
  const time = timeOf(view);
  return (
    <Page time={time} clock="09:50Z" net={['notYet', 'Not online yet', 'Not online']} stage={() => ({
      before: true, values: <ValueGrid lead={<LeadValue word wire="route" figure="XEXA to XEXB" />} />, sentence: <Sentence>Ready.</Sentence>, actions: <Button icon="play" {...press}>Dispatch</Button>,
      boxes: <Boxes flight="XAMPLE1" />, set: <SetFor flight />, line: <InPage {...STAGES.ready} />, ...foot(time, true),
    })} />
  );
}
export const check = checkStage;
