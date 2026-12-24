import { Button } from '../../base/Button.tsx';
import { LeadValue } from '../../base/LeadValue.tsx';
import { Sentence, type SentenceProps } from '../../base/Sentence.tsx';
import { Value, type ValueProps } from '../../base/Value.tsx';
import { ValueGrid } from '../../base/ValueGrid.tsx';
import type { LinePicture } from '../../line/geometry.ts';
import { Line } from '../../line/Line.tsx';
import { AppShell } from '../../shell/AppShell.tsx';
import { Header } from '../../shell/Header.tsx';
import { NavRail, type Place } from '../../shell/NavRail.tsx';
import { NetState, type NetStateProps } from '../../shell/NetState.tsx';
import cruise from '../../../../../../design-system/line/scenes/cruise.json';
import { measure } from '../line.tsx';
import { PLANE } from '../plane.ts';
import { check as shell } from './AppShell.tsx';

/**
 * The page of a flight in cruise, from data that was worked out once: `flying`, `paused` with old readings, `lost` without the core,
 * `offroute` where the aircraft can't be placed, `free` without a plan. pages/fly/cruiseScene.test.ts holds the data to the page.
 */
interface Drawn {
  places: Place[];
  header: { callsign?: string; from: string; to: string; meta: string; clock: string; old: boolean };
  net: NetStateProps;
  sentence: (Omit<SentenceProps, 'children'> & { words: string }) | null;
  lead?: ValueProps;
  values: ValueProps[];
  button: { icon: string; label: string; press: string; disabled: boolean } | null;
  line: LinePicture;
  label: string;
  list: string[];
}
const all = cruise as unknown as Record<string, Drawn>;
export const views = ['flying', 'paused', 'lost', 'offroute', 'free'];

export default function Scene({ view = 'flying' }: { view?: string }) {
  const { places, header: { from, to, ...header }, net, sentence, lead, values, button, line, label, list } = all[view];
  return (
    <div className="wl-root">
      <AppShell place="pc" nav={<NavRail places={places} value="fly" onPick={() => {}} press="nav.place" label="Places" mark="wayPoint" />}
        header={<Header {...header} route={<><b>{from}</b> to <b>{to}</b></>} net={<NetState {...net} />} />}
        stage={{
          sentence: sentence && <Sentence {...sentence}>{sentence.words}</Sentence>,
          values: <ValueGrid lead={lead && <LeadValue {...lead} />}>{values.map((v) => <Value key={v.wire} {...v} />)}</ValueGrid>,
          actions: button && <Button kind="quiet" icon={button.icon} press={button.press} disabled={button.disabled} onPress={() => {}}>{button.label}</Button>,
          line: <Line model={line} label={label} list={list} drawing={PLANE} />,
        }} />
    </div>
  );
}

export const check = (): string[] => [...shell('cruise'), ...measure()];
