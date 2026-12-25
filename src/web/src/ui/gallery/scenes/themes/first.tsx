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
      values: <>
        <p className="wl-sentence wl-sentence--ask">Hi, where do you want to go today?</p>
        <ul className="wl-value-grid wl-value-grid--row"><li className="wl-value-grid__item wl-value-grid__lead"><div className="wl-lead-value wl-lead-value--word"><span className="wl-lead-value__figure">XEXA to <input className="wl-lead-value__field" placeholder="where?" aria-label="Where to" /></span></div></li></ul>
      </>,
    })} />
  );
}
export const check = checkStage;
