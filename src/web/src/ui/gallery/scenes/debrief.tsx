import { useContext, useRef, useState } from 'react';
import data from '../../../../../../design-system/line/scenes/debrief.json';
import { Button } from '../../base/Button.tsx';
import { MoreList, type MoreRow } from '../../base/MoreList.tsx';
import { LeadValue } from '../../base/LeadValue.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { Value, type ValueProps } from '../../base/Value.tsx';
import { ValueGrid } from '../../base/ValueGrid.tsx';
import { UnderLine } from '../../lib/airports.tsx';
import { useOutsInMenu, usePhone } from '../../lib/phone.ts';
import { EndAsk, type EndAskView, type EndLines } from '../../lib/endSaid.tsx';
import { DebriefRows, type Below, type DebriefWords } from '../../lib/debrief.tsx';
import { endOfLine } from '../../line/geometry.ts';
import { Line, type LineProps } from '../../line/Line.tsx';
import { Popover } from '../../overlay/Popover.tsx';
import { AppShell } from '../../shell/AppShell.tsx';
import { Header } from '../../shell/Header.tsx';
import { NavRail } from '../../shell/NavRail.tsx';
import { NetState } from '../../shell/NetState.tsx';
import { SkyGround } from '../../shell/SkyGround.tsx';
import { clockInHead, moreInBar, moreWith } from '../more.tsx';
import { inWindow } from '../Opens.tsx';
import { Over } from '../over.ts';
import { AIRLINER } from '../plane.ts';
import { APPROACH_WORDS } from '../recorded.ts';
import { hasPresses, StepNote } from '../../base/StepNote.tsx';
import { checkStage, noted, type Drawn, type Note } from '../stagePage.tsx';

/** The debrief as pages/debrief draws it, from data that was worked out once. pages/debrief/debriefScene.test.ts holds the data to the page. */
type View = Pick<Drawn, 'title' | 'places' | 'net' | 'sentence' | 'values' | 'buttons' | 'line' | 'label' | 'list' | 'around'> & {
  questions: { key: string; sentence: NonNullable<Drawn['sentence']>; presses: Drawn['buttons'] }[] | null; lead: ValueProps | null; stops: string[]; /** On blocks: its list, and the part of the line while that is open. */ near: { title: string; rows: MoreRow[]; look: NonNullable<LineProps['look']> }; outs: { text: string; press: string; outside: string }[]; menus: boolean;
  header: Drawn['header']; free: string | null; act: string | null; steps: LineProps['steps']; activity: LineProps['activity']; /** Null: it can't be read. */ below: Below | null; ends: { from: string | null; to: string | null }; names: { from: string | null; to: string | null };
  waits?: Drawn['waits']; /** The presses of the question at the end. */ note?: Note; /** Why a lane is empty, in the page's own words. */ empty: { cantTell: string; noPath: string };
  /** How it ended, and its open correction. */ end: EndLines | null; ask: EndAskView | null;
  words: DebriefWords; measured: { link: string; close: string; words: { source: string; age: string; method: string } }; approach: Parameters<typeof DebriefRows>[0]['approach'];
};
const { done, ...others } = data as unknown as Record<string, View>;
/** What is not told of a view is as in the first one. */
const all: Record<string, View> = { done, ...Object.fromEntries(Object.entries(others).map(([name, one]) => [name, { ...done, ...one }])) };
export const views = Object.keys(all);
export const kept: Record<string, [number, number][]> = Object.fromEntries(views.map((view) => [view, view === 'done' || view === 'both' ? [[1392, 814], [800, 1280], [390, 844]] : view === 'asked' || view.startsWith('parked') || view === 'submit' || view === 'corrected' ? [[1280, 800], [1024, 768], [390, 844]] : view === 'elsewhere' || view === 'rejected, parked' || view === 'stored, report' ? [[1392, 814], [390, 844]] : [[1392, 814]]]));

const nothing = () => {};
export default function Scene({ view = 'done' }: { view?: string }) {
  const { title, places, header: { from, to, ...header }, free, net, act, sentence, lead, values, buttons, line, label, list, steps, activity, around, below, ends, names, words, measured, approach, stops, outs, menus, questions, waits, empty, near, note, end: ended, ask } = all[view], [open, setOpen] = useState<string | null>(null), opener = useRef<HTMLElement>(null), reads = open === 'on';
  const phone = usePhone(), end = note && noted(note, phone), whole = phone && !!questions?.length;
  const sky = around.sky[document.documentElement.getAttribute('data-wl-theme') === 'light' ? 'light' : 'dark'], narrow = useOutsInMenu(), { nodes, hangs } = endOfLine(line.nodes, usePhone()), own = !buttons.some((b) => b.press === 'deb.back');
  const pressed = buttons.map(({ label: text, ...b }) => <Button key={b.kind} {...b} onPress={nothing}>{text}</Button>);
  const opens = (v: ValueProps): ValueProps => ({ ...v, more: v.more && { press: v.more.press, open: false, onPress: () => setOpen(open) } });
  const route = from && to ? <><b>{from}</b> to <b>{to}</b></> : from ? <b>{from}</b> : free;
  return (
    <div className="wl-root" data-act={act ?? undefined}>
      <AppShell title={title} place="pc" nav={<NavRail places={places} value={own ? 'fly' : 'logbook'} onPick={nothing} press="nav.place" label="Places" mark="wayPoint" more={{ ...moreInBar, count: waits }} />}
        sky={<SkyGround colors={sky && [sky.left, sky.middle, sky.right]} ground={sky?.tone} {...useContext(Over)} />} header={<Header {...header} clockMore={clockInHead} more={moreWith(waits)} route={route} outs={outs.map((o) => ({ ...o, onPress: nothing }))} net={<NetState {...net} {...((menus || (narrow && outs.length > 0)) && { press: 'net.menu', open: false, onPress: nothing })} />} />}
        stage={{
          sentence: sentence && <div data-v="deb.say" tabIndex={-1}>{end ? <StepNote {...sentence} {...end} part={whole ? undefined : 'words'}>{sentence.words}</StepNote> : <Sentence {...sentence}>{sentence.words}</Sentence>}</div>,
          asks: questions?.map((q) => (phone && q.key === 'parked' ? { key: q.key, name: q.sentence.words, sentence: <div data-v="deb.say" tabIndex={-1}><StepNote {...q.sentence} {...noted({ ...Object.fromEntries(q.presses.filter((b) => b.kind !== 'link').map((b) => [b.kind, b])), answers: [], outs: { on: q.presses.filter((b) => b.kind === 'link'), without: [], stop: [] } } as Note, phone)}>{q.sentence.words}</StepNote></div> } : { key: q.key, name: q.sentence.words, sentence: <div data-v="deb.say" tabIndex={-1}><Sentence {...q.sentence}>{q.sentence.words}</Sentence></div>, presses: q.presses.map(({ label: text, ...b }) => <Button key={b.press} {...b} onPress={nothing}>{text}</Button>) })),
          values: <ValueGrid lead={lead && <LeadValue {...opens(lead)} />}>{values.map((v) => <Value key={v.wire} {...opens(v)} />)}</ValueGrid>,
          actions: end ? !whole && hasPresses(end, phone) && <StepNote {...end} part="presses" /> : phone && pressed.length === 2 && questions?.some((q) => q.key === 'unread') ? <div className="wl-app-shell__pair">{pressed}</div> : pressed,
          line: <Line model={{ ...line, nodes: nodes.map((n) => ({ ...n, press: stops.includes(n.id) ? { id: 'more.stop', open: reads && n.id === 'on', run: n.id === 'on' ? (from: HTMLElement) => { opener.current = from; setOpen('on'); } : nothing } : undefined })) }} look={reads ? near.look : null} still={reads || undefined} label={label} list={list} drawing={AIRLINER} steps={steps && { ...steps, under: hangs }} activity={activity}>
            {(place, stepsAt, taken) => <UnderLine view={place} steps={stepsAt} taken={taken} light={around.light} winds={line.winds} airports={[]} still={false} />}</Line>,
          below: below && <DebriefRows below={below} approach={approach} approachWords={{ ...APPROACH_WORDS, cantTell: () => empty.cantTell, noPath: () => empty.noPath }} ends={ends} names={names} words={words} measured={measured} read={() => null} busy={() => false} lost={false} end={ended && { lines: ended, lost: false, open: view === 'corrected', onOpen: nothing }} onMute={nothing} onCompare={nothing} />,
        }} />
      {ask && view === 'corrected' && <EndAsk ask={ask} refused={null} busy={null} lost={false} onEnd={nothing} onAirport={nothing} onReport={nothing} onSave={nothing} onUndo={nothing} onClose={nothing} />}
      <Popover anchor={opener} open={reads} onClose={() => setOpen(null)} title={near.title} heading close="Close"><MoreList rows={near.rows} /></Popover>
    </div>
  );
}
/** The page scrolls to its rows. In them a figure stands beside others with a line under it, so their labels are not those of the head. */
export function check(view?: string): string[] {
  const main = document.querySelector('main')!, rows = document.querySelector('.wl-app-shell__below'), wrong: string[] = [];
  // Over the page stands its correction, and that is what is looked at.
  if (view === 'corrected') return inWindow('.wl-dialog');
  if (!rows) return checkStage();
  const wide = [...rows.querySelectorAll('*')].filter((e) => !e.closest('.wl-said, svg') && e.getBoundingClientRect().right > innerWidth + 1);
  if (main.scrollWidth > main.clientWidth || wide.length) wrong.push(`the rows are wider than the page: ${wide[0]?.textContent?.slice(0, 40)}`);
  // While a countdown runs, the press that stops it is on the screen without scrolling.
  // Where two count at once there is one for each.
  if (view === 'both' && document.querySelectorAll('[data-press="deb.leave"], [data-press="dis.stop"]').length !== 2) wrong.push('a countdown has no press');
  for (const stop of document.querySelectorAll('[data-press="deb.leave"], [data-press="dis.stop"]')) if (stop.getBoundingClientRect().bottom > main.getBoundingClientRect().bottom) wrong.push('the press that stops the countdown is out of sight');
  rows.remove();
  wrong.push(...checkStage().filter((w) => !/^\d+ px are cut off$/.test(w)));
  main.append(rows);
  return wrong;
}
