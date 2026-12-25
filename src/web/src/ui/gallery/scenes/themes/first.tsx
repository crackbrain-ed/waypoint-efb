import { Greeting } from '../../../base/Greeting.tsx';
import { WhereTo } from '../../../form/WhereTo.tsx';
import { InPage } from '../../line.tsx';
import { STAGES } from '../../flight.ts';
import { Boxes, foot, SetFor } from '../../before.tsx';
import { checkStage, keptOf, Page, timeOf, TIMES } from '../../page.tsx';

/** The first screen: the greeting, the form with the one box that is missing, the line's start, and the weather here. */
export const views: string[] = TIMES;
export const kept = keptOf();

export default function Scene({ view }: { view?: string }) {
  const time = timeOf(view);
  return (
    <Page time={time} clock="09:50Z" net={['notYet', 'Not online yet', 'Not online']} bare stage={() => ({
      before: true, boxes: <Boxes />, set: <SetFor />, line: <InPage {...STAGES.ready} />, ...foot(time, false),
      values: <><Greeting>Hi, where do you want to go today?</Greeting><WhereTo before="XEXA to" hint="where?" label="Where to" press="example" value="" onCode={() => {}} onChange={() => {}} /></>,
    })} />
  );
}
export const check = checkStage;
