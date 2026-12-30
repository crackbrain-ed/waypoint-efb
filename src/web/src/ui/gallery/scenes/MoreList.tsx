import { Button } from '../../base/Button.tsx';
import { MoreList } from '../../base/MoreList.tsx';
import { State } from '../State.tsx';

const press = { press: 'example', onPress: () => {} };
/** The panel it stands in, without its place over the page. */
const Panel = ({ height, children }: { height?: number; children: React.ReactNode }) => <div className="wl-popover" style={{ position: 'static', width: '100%', maxWidth: 430, height }}>{children}</div>;
const STEPS = ['Open the page', 'Sign in', 'XEXA to XEXB', 'Aircraft XX-AAA', 'Off blocks 10:03Z', 'Alternate XEXC', 'Generate the plan', 'Read the plan'];

export const views = ['states', 'long'];

export default function Scene({ view }: { view?: string }) {
  if (view === 'long') {
    return (
      <div className="g-states">
        <State name="long words">
          <Panel><MoreList title="Fuel" rows={[{ label: 'Read from', text: 'the plan at the last waypoint passed, because the aircraft does not report its own figure' }, { label: 'How it is measured', text: "The plan's fuel at the last waypoint passed." }]} /></Panel>
        </State>
        <State name="all steps, scrolling inside"><Panel height={240}><MoreList title="Plan" rows={STEPS.map((label, i) => ({ label, text: i < 6 ? 'done' : i === 6 ? 'at work' : undefined }))} /></Panel></State>
      </div>
    );
  }
  return (
    <div className="g-states">
      <State name="the facts behind a value"><Panel><MoreList title="Fuel" rows={[{ label: 'Planned', text: '5,900 kg', tag: 'plan' }, { label: 'On board', text: '3,180 kg' }, { label: 'Read from', text: 'the sim, 4 s ago' }]} /></Panel></State>
      <State name="under a heading"><Panel><MoreList title="At the stand" rows={[{ label: 'Wind here', text: '250° 8 kt' }, { head: true, label: 'From the plan', text: 'Example, read 10:00Z' }, { label: 'Air time', text: '35 min' }, { label: 'Alternate', text: 'XEXC' }, { head: true, label: 'About this time' }, { label: 'How it is measured', text: 'It is a time of the plan and no slot.' }]} /></Panel></State>
      <State name="with presses"><Panel><MoreList title="Plan" rows={[{ label: 'Alternate', text: 'XEXC' }]} actions={<><Button kind="quiet" {...press}>Read it again</Button><Button kind="link" {...press}>Open the page</Button></>} /></Panel></State>
    </div>
  );
}

/** A long list scrolls in its panel and does not push it. */
export function check(view?: string): string[] {
  const wrong: string[] = [];
  for (const list of document.querySelectorAll('.wl-more-list')) {
    const at = list.getBoundingClientRect(), panel = list.parentElement!.getBoundingClientRect();
    if (at.bottom > panel.bottom || at.right > panel.right || list.scrollWidth > list.clientWidth) wrong.push('a list is larger than its panel');
  }
  if (view === 'long' && ![...document.querySelectorAll('.wl-more-list')].some((l) => l.scrollHeight > l.clientHeight)) wrong.push('nothing scrolls');
  return wrong;
}
