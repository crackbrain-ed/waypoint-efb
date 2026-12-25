import { Button } from '../../../base/Button.tsx';
import { Sentence } from '../../../base/Sentence.tsx';
import { AtWork, foot } from '../../before.tsx';
import { STAGES } from '../../flight.ts';
import { InPage } from '../../line.tsx';
import { checkStage, keptOf, Page, press, timeOf, TIMES } from '../../page.tsx';

/** The one step wayPoint can't take: the tag, the hand and the words say so, and the stop on the line. */
export const views: string[] = TIMES;
export const kept = keptOf();

export default function Scene({ view }: { view?: string }) {
  const time = timeOf(view);
  return (
    <Page time={time} clock="09:50Z" net={['notYet', 'Not online yet', 'Not online']} stage={() => ({
      before: true, values: <AtWork word="Filing" />, sentence: <Sentence tone="turn" tag="Your turn" icon="hand">The network wants to know you are human. Tick the box on its page.</Sentence>,
      actions: <Button icon="external" {...press}>Open the page</Button>, line: <InPage {...STAGES.file} />, ...foot(time, true, 1),
    })} />
  );
}
export const check = checkStage;
