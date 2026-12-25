import { useRef, useState } from 'react';
import { Button } from '../base/Button.tsx';
import { LeadValue } from '../base/LeadValue.tsx';
import { MoreList, type MoreRow } from '../base/MoreList.tsx';
import { Sentence, type SentenceProps } from '../base/Sentence.tsx';
import { Value, type ValueProps } from '../base/Value.tsx';
import { ValueGrid } from '../base/ValueGrid.tsx';
import type { LinePicture } from '../line/geometry.ts';
import { Line } from '../line/Line.tsx';
import { Popover } from '../overlay/Popover.tsx';
import { AppShell } from '../shell/AppShell.tsx';
import { Header } from '../shell/Header.tsx';
import { NavRail, type Place } from '../shell/NavRail.tsx';
import { NetState, type NetStateProps } from '../shell/NetState.tsx';
import type { WindOver } from '../line/WindArrow.tsx';
import { SkyGround, type SkyColour } from '../shell/SkyGround.tsx';
import { Foot, Pictures, UnderLine, useShown, type Airport, type Light } from '../lib/airports.tsx';
import { measure } from './line.tsx';
import { arrowsSeen, readable } from './readable.ts';
import { footApart } from './weather.tsx';
import { check as shell } from './scenes/AppShell.tsx';

/**
 * The page of a flight in one of its stages, from data that was worked out once. pages/fly/stageScenes.test.ts holds the data to the page.
 */
export interface Drawn {
  title: string;
  places: Place[];
  header: { callsign?: string; from: string; to: string; meta: string; clock: string; old: boolean };
  net: NetStateProps;
  sentence: (Omit<SentenceProps, 'children'> & { words: string }) | null;
  lead?: ValueProps;
  values: ValueProps[];
  button: { icon: string; label: string; press: string; disabled: boolean } | null;
  /** The list behind each value, by its id. */
  lists: Record<string, { title: string; rows: MoreRow[] }>;
  /** The list behind each stop of the line. */
  stops: Record<string, { title: string; rows: MoreRow[] }>;
  line: LinePicture & { winds: WindOver[] };
  label: string;
  list: string[];
  /** The sky of both themes, the light on the line, and the airports of the foot. */
  around: { sky: Record<'dark' | 'light', { left: SkyColour; middle: SkyColour; right: SkyColour; tone: SkyColour } | null>; light: Light; airports: (Airport & { list: { title: string; rows: MoreRow[] } })[] };
}

export function StagePage({ drawn }: { drawn: Drawn }) {
  const { title, places, header: { from, to, ...header }, net, sentence, lead, values, button, lists, stops, line, label, list, around } = drawn;
  const sky = around.sky[document.documentElement.getAttribute('data-wl-theme') === 'light' ? 'light' : 'dark'], { shown, phone } = useShown(around.airports);
  const modes = { label: 'Weather as', brief: 'Brief', metar: 'METAR', press: 'wx.side' };
  const [open, setOpen] = useState<{ id: string; list: { title: string; rows: MoreRow[] } } | null>(null), opener = useRef<HTMLElement>(null);
  const opens = (v: ValueProps): ValueProps => ({ ...v, more: v.more && { press: v.more.press, open: open?.id === v.wire, onPress: (from) => { opener.current = from; setOpen({ id: v.wire, list: lists[v.wire] }); } } });
  const nodes = line.nodes.map((n) => ({ ...n, press: { id: 'more.stop', open: open?.id === `stop ${n.id}`, run: (from: HTMLElement) => { opener.current = from; setOpen({ id: `stop ${n.id}`, list: stops[n.id] }); } } }));
  return (
    <div className="wl-root">
      <AppShell title={title} place="pc" nav={<NavRail places={places} value="fly" onPick={() => {}} press="nav.place" label="Places" mark="wayPoint" />}
        sky={<SkyGround colors={sky && [sky.left, sky.middle, sky.right]} ground={sky?.tone} />}
        header={<Header {...header} route={<><b>{from}</b> to <b>{to}</b></>} net={<NetState {...net} />} />}
        stage={{
          sentence: sentence && <Sentence {...sentence}>{sentence.words}</Sentence>,
          values: <ValueGrid lead={lead && <LeadValue {...opens(lead)} />}>{values.map((v) => <Value key={v.wire} {...opens(v)} />)}</ValueGrid>,
          actions: button && <Button kind="quiet" icon={button.icon} press={button.press} disabled={button.disabled} onPress={() => {}}>{button.label}</Button>,
          line: <Line model={{ ...line, nodes }} label={label} list={list} drawing={null}>{(place, steps) => <UnderLine view={place} steps={steps} light={around.light} winds={line.winds} airports={shown} still={false} />}</Line>,
          ...(shown.length > 0 && {
            foot: <Foot airports={shown} phone={phone} modes={modes} wire="wx.brief" of={({ end }) => ({ mode: 'brief', onMode: () => {}, more: { press: 'wx.more', open: false, onPress: (from) => { opener.current = from; setOpen({ id: end, list: around.airports.find((a) => a.end === end)!.list }); } } })} />,
            pictures: <Pictures airports={shown} phone={phone} still={false} />,
          }),
        }} />
      <Popover anchor={opener} open={open !== null} onClose={() => setOpen(null)} title={open?.list.title ?? ''} heading close="Close">{open && <MoreList rows={open.list.rows} />}</Popover>
    </div>
  );
}

/** The page as it stands, for every stage. */
export function checkStage(): string[] {
  const wrong = [...shell('cruise'), ...measure()], tops = (selector: string) => [...document.querySelectorAll(selector)].map((e) => e.getBoundingClientRect());
  const labels = tops('.wl-value__label .wl-value__name'), lead = tops('.wl-lead-value__name')[0], small = labels[0];
  // The labels of a row stand on one line, a tag beside one or not.
  for (const a of labels) for (const b of labels) if (Math.abs(a.top - b.top) > 0.1 && Math.abs(a.top - b.top) < 12) wrong.push(`two labels of a row are ${Math.abs(a.top - b.top)} px apart`);
  if (window.innerWidth > 900 && lead && small && document.querySelector('.wl-value-grid:not(.wl-value-grid--row)') && Math.abs(lead.top - small.top) > 0.6) wrong.push(`the large value begins ${lead.top - small.top} px off the first row`);
  const values = tops('.wl-app-shell__values')[0], said = tops('.wl-app-shell__said')[0], figure = tops('.wl-lead-value')[0];
  if (values && said && figure && said.top - Math.max(values.bottom, figure.bottom) < 12) wrong.push('the sentence stands tight under the values');
  if (document.querySelector('.wl-app-shell__foot') && !document.querySelector('.wl-weather-block')) wrong.push('a foot without content takes room');
  wrong.push(...footApart(), ...readable(), ...arrowsSeen());
  for (const word of document.querySelectorAll('.wl-digits__word')) if (parseFloat(getComputedStyle(word).fontSize) > 14) wrong.push('"about" is as large as the time');
  return wrong;
}
