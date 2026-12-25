import { Sentence } from '../../base/Sentence.tsx';
import { AppShell } from '../../shell/AppShell.tsx';
import { NavRail } from '../../shell/NavRail.tsx';
import { places } from '../tree.tsx';

/** wayPoint did not answer since the page was opened: the frame and one sentence. pages/around/NoAnswer.test.ts holds it to the page. */
export const kept: [number, number][] = [[1280, 800], [390, 844]];

export default function Scene() {
  return (
    <div className="wl-root">
      <AppShell title="wayPoint" place="pc" nav={<NavRail places={places} label="Places" mark="wayPoint" />} header={null} stage={{ sentence: <Sentence tone="caution">wayPoint isn't answering.</Sentence>, line: null }} />
    </div>
  );
}
