import { Sentence } from '../../../base/Sentence.tsx';
import { AtWork, foot } from '../../before.tsx';
import { STAGES } from '../../flight.ts';
import { InPage } from '../../line.tsx';
import { checkStage, keptOf, Page, timeOf, TIMES } from '../../page.tsx';

/** wayPoint books the flight: its small steps stand under the stop. */
export const views: string[] = TIMES;
export const kept = keptOf();

export default function Scene({ view }: { view?: string }) {
  const time = timeOf(view);
  return (
    <Page time={time} clock="09:50Z" net={['notYet', 'Not online yet', 'Not online']} stage={() => ({
      before: true, values: <AtWork word="Booking" />, sentence: <Sentence tone="working" icon="ticket" time="2 s">wayPoint books XEXA to XEXB with Example Air.</Sentence>, line: <InPage {...STAGES.book} />, ...foot(time, true),
    })} />
  );
}
export const check = checkStage, stillElsewhere = true;
