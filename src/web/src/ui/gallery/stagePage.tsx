import { useContext, useRef, useState } from 'react';
import { flushSync } from 'react-dom';
import { Button } from '../base/Button.tsx';
import { LeadValue } from '../base/LeadValue.tsx';
import { MoreList, type MoreRow } from '../base/MoreList.tsx';
import { Sentence, type SentenceProps } from '../base/Sentence.tsx';
import { hasPresses, StepNote, useAskRow, type StepPress } from '../base/StepNote.tsx';
import { Value, type ValueProps } from '../base/Value.tsx';
import { ValueGrid } from '../base/ValueGrid.tsx';
import type { StripApp } from '../data/AppStrip.tsx';
import { EventLine, type EventLineProps } from '../data/EventLine.tsx';
import { wholeOf, type LinePicture } from '../line/geometry.ts';
import { inPlace, ownRow } from '../lib/inPlace.ts';
import { Line, LineViews, type LineProps } from '../line/Line.tsx';
import type { StepsUnderProps } from '../line/StepsUnder.tsx';
import { Menu } from '../overlay/Menu.tsx';
import { WhereTo } from '../form/WhereTo.tsx';
import { Popover } from '../overlay/Popover.tsx';
import { useLowPhone, useOutsInMenu, useSmallPc } from '../lib/phone.ts';
import { AppShell } from '../shell/AppShell.tsx';
import { Header } from '../shell/Header.tsx';
import { NavRail, type Place } from '../shell/NavRail.tsx';
import { Between } from '../weather/Between.tsx';
import { NetState, type NetStateProps } from '../shell/NetState.tsx';
import type { WindOver } from '../line/WindArrow.tsx';
import { SkyGround, type SkyColour } from '../shell/SkyGround.tsx';
import { Foot, Pictures, UnderLine, useShown, type Airport, type Light } from '../lib/airports.tsx';
import { measure } from './line.tsx';
import { Over } from './over.ts';
import { arrowsSeen, readable } from './readable.ts';
import { footApart } from './weather.tsx';
import { afterPictures } from './look.ts';
import { check as shell } from './scenes/AppShell.tsx';
import { clockInHead, moreInBar, moreWith } from './more.tsx';
import { AIRLINER } from './plane.ts';

/**
 * The page of a flight in one of its stages, from data that was worked out once. pages/fly/stageScenes.test.ts holds the data to the page.
 */
export interface Drawn {
  title: string;
  places: Place[];
  header: { callsign?: string; from: string; to: string; /** In the place of both, where neither is known. */ free?: string; meta: string; clock: string; old: boolean };
  net: NetStateProps;
  /** How the flight goes, where that is not as planned. */
  sign?: { icon: string; text: string; tone: string };
  sentence: (Omit<SentenceProps, 'children'> & { words: string; ends?: boolean }) | null;
  lead?: ValueProps & { word?: boolean };
  /** The action of the step in front, its small steps under their stop in a wide window and on a phone, and what moves on the line. */
  act?: string;
  /** Between the stands: the words over the line keep their places from stage to stage. */
  flying?: boolean;
  steps?: Record<'wide' | 'phone', UnderStop | null> & { /** On a small PC, where it is another list. */ small?: UnderStop | null };
  /** The signs of the apps under Launch. */
  apps?: StripApp[];
  moves?: { kind: 'run' | 'ask'; from: number; to: number; doneAt: number | null; work: boolean } | null;
  route?: number;
  values: ValueProps[];
  buttons: { kind: 'filled' | 'quiet' | 'link'; icon?: string; label: string; press: string; disabled?: boolean; opens?: boolean }[];
  /** The answers under a question whether the flight goes back or elsewhere. */
  going?: { words: string; presses: { press: string; label: string }[]; where?: { label: string; codes: string[]; names: string[] }; typed?: string; unknown?: NonNullable<Drawn['sentence']> };
  /** What is for the whole flight, whatever is asked. */
  edge?: NotePress;
  /** The press that stops the flight while Dispatch runs, after the others. */
  stop?: NotePress;
  /** What stands with the sentence. */
  note?: Note;
  /** Several that stand at once, each with its sentence and its presses. */
  questions?: { key: string; sentence: NonNullable<Drawn['sentence']>; note: Note }[];
  atc: ValueProps | null;
  next: ValueProps['next'] | null;
  /** How many asks wait in More. */
  waits?: { n: number; words: string };
  /** A controller waits: rings leave the aircraft. */
  calls: boolean;
  /** The press under the list of the large value. */
  clear: { label: string; press: string; disabled: boolean } | null;
  outs: { icon: string; text: string; press: string; href?: string; outside: string }[];
  menu: { icon: string; text: string; press: string; href?: string; outside?: string }[];
  /** The list behind each value, by its id. */
  lists: Record<string, { title: string; rows: MoreRow[] }>;
  /** The list behind each stop of the line. */
  stops: Record<string, { title: string; rows: MoreRow[] }>;
  line: LinePicture & { winds: WindOver[] };
  label: string;
  list: string[];
  /** The sky of both themes, the light on the line, and the airports of the foot. */
  /** What each event asks, while Dispatch runs: in a wide window and on a phone. */
  notes?: Record<'wide' | 'phone', { text: string; when?: string; against?: true; links: { press: string; text: string; name?: string }[] }[]>;
  around: { time?: string; sky: Record<'dark' | 'light', { left: SkyColour; middle: SkyColour; right: SkyColour; tone: SkyColour } | null>; light: Light; ground: boolean; airports: (Airport & { list: { title: string; rows: MoreRow[] } })[]; events: Record<'from' | 'to', EventLineProps['event'] | null>; modes: { from?: 'brief' | 'metar'; to?: 'brief' | 'metar' } };
}

type NotePress = Omit<StepPress, 'onPress'>;
export interface Note { filled?: NotePress; quiet?: NotePress; /** Several that weigh the same. */ answers?: NotePress[]; /** They stand under the words. */ below: boolean; /** Its quiet press stops a countdown. */ counts?: true; /** A step asks it: it stands in a row. */ asked?: true; outs: Record<'on' | 'without' | 'stop', NotePress[]> }
type StepOf = StepsUnderProps['steps'][number];
type UnderStop = Omit<StepsUnderProps, 'words' | 'steps' | 'onAll' | 'left'> & { under: string; all: boolean; steps: Omit<StepOf, 'press'>[] };
const stepWords: StepsUnderProps['words'] = { states: { toCome: 'to come', work: 'at work', done: 'done', turn: 'your turn', failed: 'failed', stopped: 'stopped', unknown: 'not known' }, turn: 'Your turn', all: 'All steps' };
const appWords: typeof stepWords = { ...stepWords, states: { ...stepWords.states, work: 'starting', done: 'running', stopped: 'not running' }, all: 'Your apps' };
const signWords = { notRunning: 'not running', running: 'running', failed: "didn't start", unknown: 'not known' };
function hung(under: UnderStop | null | undefined): LineProps['steps'] {
  if (!under) return null;
  const { all, ...rest } = under;
  return { ...rest, words: under.under === 'start' ? appWords : stepWords, ...(all && { onAll: () => {} }) };
}

/** With little room the line that says only how it ends is left to the list. */
const said = ({ words, ends, second, ...s }: NonNullable<Drawn['sentence']>, little: boolean) => ({ ...s, second: little && ends ? undefined : second, children: words });
const nothing = () => {};
/** A press that does nothing here. `stop`: the last way out. */
export const noted = ({ filled, quiet, answers = [], outs, below }: Note, phone: boolean, stop?: NotePress | false) => {
  const all = (list: NotePress[]) => list.map((b) => ({ ...b, onPress: nothing }));
  return { below, filled: filled && all([filled])[0], quiet: quiet && all([quiet])[0], answers: all(answers), outs: { on: all(outs.on.filter((b) => !phone || b.press !== 'report.open')), without: all(outs.without), stop: all([...outs.stop, ...(stop ? [stop] : [])]) } };
};
const pressed = ({ label, icon, ...b }: Omit<Drawn['buttons'][number], 'icon'> & { icon?: string | null }) => <Button key={b.kind + b.press} {...b} icon={icon ?? undefined} start={b.kind === 'link'} onPress={nothing}>{label}</Button>;

/** A link where the page has one, to nowhere, and a press that does nothing here. */
const goes = <T extends { href?: string }>({ href, ...way }: T) => ({ ...way, ...(href ? { href: 'https://example.test/' } : { onPress: () => {} }) });

type Shown = { title: string; rows: MoreRow[]; presses?: { press: string; label: string; icon: string | null; disabled: boolean }[]; ofp?: string | null };
/** What can be done from a list. */
const under = ({ presses = [], ofp }: Shown, clear?: Drawn['clear'] | null) => (clear || ofp || presses.length > 0) && <>
  {clear && <Button kind="quiet" press={clear.press} onPress={() => {}}>{clear.label}</Button>}
  {presses.map((p) => <Button key={p.press} kind="link" icon={p.icon ?? undefined} press={p.press} disabled={p.disabled} onPress={() => {}}>{p.label}</Button>)}
  {ofp && <a className="wl-button wl-button--link" href="https://example.test/" data-press="out.ofp">Open the OFP</a>}
</>;

/** Takes the small steps away, and gives them back. */
let bare: ((on: boolean) => void) | null = null;
export function StagePage({ drawn: whole, unknown, looks = false }: { drawn: Drawn; unknown?: boolean; /** At the whole flight. */ looks?: boolean }) {
  const [without, setWithout] = useState(false), drawn: Drawn = without && whole.steps ? { ...whole, steps: { wide: null, phone: null } } : whole;
  bare = setWithout;
  const { title, places, header: { from, to, free, ...header }, net, sign, sentence, lead, values, buttons, stop, edge, atc, next, calls, clear, outs, menu, lists, stops, line, label, list, act, flying, steps, apps, moves, route, waits, questions, around, notes, note, going } = drawn;
  const items = [...(useOutsInMenu() ? outs : []), ...menu], [menued, setMenued] = useState(false), [open, setOpen] = useState<{ id: string; list: Shown } | null>(null), opener = useRef<HTMLElement>(null);
  const over = useContext(Over), sky = around.sky[document.documentElement.getAttribute('data-wl-theme') === 'light' ? 'light' : 'dark'], { shown, phone } = useShown(around.airports, around.ground), tight = !!steps?.wide || !!questions || (phone && !!act && !!atc);
  const eventAt = (end: 'from' | 'to') => around.events[end] && <EventLine event={around.events[end]} opens="opens Events" wire="evt.foot" press="evt.open" onOpen={() => {}} />;
  const modes = { label: 'Weather as', brief: 'Briefing', press: 'wx.side' };
  const opens = (v: ValueProps): ValueProps => ({ ...v, more: v.more && { press: v.more.press, open: open?.id === v.wire, onPress: (from) => { opener.current = from; setOpen({ id: v.wire, list: lists[v.wire] }); } } });
  const stopped = (id: string, crowd: readonly string[]) => {
    // They stand before the plan's heading, as on the page.
    const { rows } = stops[id], at = rows.findIndex((r) => r.head), head = at < 0 ? rows.length : at;
    setOpen({ id: `stop ${id}`, list: { ...stops[id], rows: [...rows.slice(0, head), ...crowd.filter((one) => one !== id).map((one) => ({ label: stops[one].title, text: 'close beside it', press: { id: 'more.beside', onward: true, run: () => stopped(one, crowd) } })), ...rows.slice(head)] } });
  };
  // On a low phone it stands with the last of several questions.
  const rows = questions ? inPlace(questions, (q) => !!q.note.counts) : note?.asked && sentence ? [{ key: 'one', sentence, note }] : null, base = rows?.filter((q) => !(questions && ownRow(q.key, !!q.note.counts))) ?? [], several = base.length > 1;
  const low = useLowPhone(), smallPc = useSmallPc(), its = several ? undefined : base[0]?.note ?? note, one = its && noted(its, phone, stop), links = one && [...one.outs.on, ...one.outs.without, ...one.outs.stop], apart = several && !low && stop ? [{ kind: 'link' as const, ...stop }] : [];
  const waiting = !!act && !moves?.work && !!(note?.filled ?? questions?.some((q) => q.note.filled));
  const row = useAskRow(), side = { ...(one && !one.below && { ...one, ...(rows && its!.counts && { quiet: undefined }) }), ...(edge && { quiet: { ...edge, onPress: nothing } }) }, atEdge = hasPresses(side, phone) ? [<StepNote key="presses" {...side} part="presses" />] : [];
  const beside = questions ? buttons.map(pressed) : [], actions = several ? [...atEdge, ...beside, ...apart.map(pressed)] : [...beside, ...atEdge, ...(sentence || phone ? [] : links!.map((b) => pressed({ kind: 'link', ...b })))];
  const all = wholeOf(line), views = all ? <span><LineViews leg={looks} words={{ label: 'Line as', phase: 'Phase', leg: 'Leg' }} onPick={nothing} /></span> : flying && line.heights.length > 0 ? null : undefined;
  const nodes = line.nodes.map((n) => ({ ...n, press: stops[n.id] && { id: 'more.stop', open: open?.id === `stop ${n.id}`, run: (from: HTMLElement, crowd: readonly string[]) => { opener.current = from; stopped(n.id, crowd); } } }));
  const asked = sentence && one && !rows && <StepNote {...said(sentence, phone && !!atc)} {...one} part={one.below ? undefined : 'words'} />;
  return (
    <div className="wl-root" data-act={act}>
      <AppShell title={title} place="pc" nav={<NavRail places={places} value="fly" onPick={() => {}} press="nav.place" label="Places" mark="wayPoint" more={{ ...moreInBar, count: waits }} />}
        sky={<SkyGround colors={sky && [sky.left, sky.middle, sky.right]} ground={sky?.tone} {...over} />}
        header={<Header {...header} sign={sign && { ...sign, ...(sign.tone === 'wrong' ? { wire: 'emg.sign', press: 'emg.sign' } : { wire: 'going.sign', press: 'going.sign' }), open: false, onPress: nothing }} clockMore={clockInHead} more={moreWith(waits)} route={free ?? <><b>{from}</b> to <b>{to}</b></>} outs={outs.map(goes)}
          net={<NetState {...net} {...(items.length > 0 && { press: 'net.menu', open: menued, onPress: (from) => { opener.current = from; setMenued(true); } })} />} />}
        stage={{
          sentence: going ? <><div className="wl-page-fly__ask" data-ask="going"><div>{asked}</div><div className="wl-page-fly__answers" role="group" aria-label={going.words}>{going.where && <div><WhereTo small hint="where?" label="Where to" press="going.other" value={(unknown && going.typed) || ''} onCode={nothing} onChange={nothing} ideas={{ ...going.where, press: 'going.yes', name: (code) => going.where!.names[going.where!.codes.indexOf(code)] }} /></div>}{going.presses.map((b) => <Button key={b.press} kind="quiet" press={b.press} onPress={nothing}>{b.label}</Button>)}</div></div>{unknown && going.unknown && <div className="wl-page-fly__no"><Sentence {...said(going.unknown, phone)} /></div>}</> : asked, answers: !!going, asks: rows?.map((q) => row({ key: q.key, alone: !questions, said: said(q.sentence, phone && (!!questions || !!atc)), note: noted(q.note, phone, (!several || low) && q === base.at(-1) && stop), whole: several || q.note.below, counts: !!q.note.counts, late: !!questions && ownRow(q.key, !!q.note.counts) })),
          tight, flying, network: net.state !== 'offline' && !(phone && calls),
          values: <ValueGrid lead={lead && <LeadValue {...opens(lead)} />}>{values.map((v) => <Value key={v.wire} {...opens(v)} />)}</ValueGrid>,
          atc: atc && <Value {...opens(atc)} call whole={!tight} />,
          next: next && <Value wire="atc.next" whole={!tight} next={next} />,
          actions: actions.length > 0 && actions,
          line: <Line model={{ ...line, nodes }} look={looks ? all : null} views={views} label={label} list={list} drawing={AIRLINER} activity={calls ? { kind: 'ask', work: true, from: line.aircraft.at, to: line.aircraft.at } : moves} steps={hung(phone ? steps?.phone : (smallPc && steps?.small) || steps?.wide)} apps={apps && { id: 'start', apps, states: signWords }} route={route}>{(place, steps, taken) => <UnderLine view={place} steps={steps} taken={taken} light={around.light} winds={line.winds} airports={shown} still={false} />}</Line>,
          notes: notes?.[phone ? 'phone' : 'wide'].filter((n) => !(phone && waiting) || n.against).map(({ text, when, links }) => <><span data-v="evt.notes">{text}{when && <span className="wl-event-line__else">, {when}</span>}</span>{' '}{links.map((l) => <a key={l.text} className="wl-button wl-button--link wl-button--beside" href="https://example.test/" target="_blank" rel="noopener noreferrer" aria-label={l.name} data-press={l.press}>{l.text}</a>)}</>),
          ...(around.time && shown.length === 2 && { between: <div data-v="more.flightTime"><Between time={around.time} tag="plan" /></div> }),
          ...(shown.length > 0 && {
            foot: <Foot airports={shown} phone={phone} crowded={(questions?.length ?? 0) > 2} ground={around.ground} event={{ from: eventAt('from'), to: eventAt('to') }} modes={modes} wire="wx.brief" wires={{ local: 'foot.local', zulu: 'foot.zulu', light: 'foot.daydark', then: 'foot.then', caution: 'foot.said' }} of={({ end }) => ({ mode: around.modes[end] ?? 'brief', onMode: () => {}, more: { press: 'wx.more', open: false, onPress: (from) => { opener.current = from; setOpen({ id: end, list: around.airports.find((a) => a.end === end)!.list }); } } })} />,
            pictures: !(phone && steps && (questions || atc)) && <Pictures airports={shown} phone={phone} still={false} bare={over !== null} />,
          }),
        }} />
      <Popover key={open?.id} anchor={opener} open={open !== null} onClose={() => setOpen(null)} title={open?.list.title ?? ''} heading close="Close">{open && <MoreList rows={open.list.rows} actions={under(open.list, open.id === lead?.wire ? clear : null)} />}</Popover>
      <Popover anchor={opener} open={menued && items.length > 0} onClose={() => setMenued(false)} title={net.text} close="Close" narrow list><Menu label={net.text} items={items.map(goes)} onClose={() => setMenued(false)} /></Popover>
    </div>
  );
}

/** An event that comes or goes moves nothing: the line and the weather stand where they stand without it. */
function eventMoves(): string[] {
  const events = [...document.querySelectorAll<HTMLElement>('.wl-weather-block__event')], where = () => [...document.querySelectorAll('.wl-app-shell__line, .wl-app-shell__foot, .wl-weather-block__head')].map((e) => { const { top, bottom } = e.getBoundingClientRect(); return [top, bottom].map(Math.round).join(); }).join(' ');
  if (!events.length) return [];
  const held = where();
  for (const e of events) e.style.display = 'none';
  const without = where();
  for (const e of events) e.style.display = '';
  return held === without ? [] : [`the event moves the page: ${held}, without it ${without}`];
}

/** What an event asks comes a moment after the page: no stop of the line, no press over it and no airport moves for it. */
function notesMove(): string[] {
  const notes = document.querySelector<HTMLElement>('.wl-app-shell__notes'), where = () => [...document.querySelectorAll('.wl-line-node circle, .wl-app-shell__top button, .wl-weather-block__head')].map((e) => Math.round(e.getBoundingClientRect().top + document.querySelector('.wl-app-shell__stage')!.scrollTop)).join(' ');
  if (!notes) return [];
  const stage = document.querySelector('.wl-app-shell__stage')!, scrolls = stage.scrollHeight > stage.clientHeight, held = where();
  notes.style.display = 'none';
  const without = where();
  notes.style.display = '';
  // A page that is longer than its window has its foot under the lines.
  const least = scrolls ? document.querySelectorAll('.wl-line-node circle, .wl-app-shell__top button').length : Infinity, first = (all: string) => all.split(' ').slice(0, least).join(' ');
  return first(held) === first(without) ? [] : [`the lines of the events move the page: ${held}, without them ${without}`];
}

/** The small steps come and go, and the line stands still, in a window however low. It is lifted only as far as they need where they have no room under it. On a phone the rows over it move together for them. The debrief draws its page itself and has none that go. */
function stepsMove(): string[] {
  const box = (selector: string) => document.querySelector(selector)?.getBoundingClientRect(), steps = box('.wl-line__steps');
  if (!steps || !bare || innerWidth <= 700) return [];
  const stops = () => new Map([...document.querySelectorAll('.wl-line-node')].map((n) => [n.querySelector('text')?.textContent ?? '', n.querySelector('circle')?.getBoundingClientRect().top ?? 0]));
  const held = stops(), room = box('.wl-line__room')!;
  flushSync(() => bare!(true));
  const without = stops(), alone = box('.wl-line__steps');
  flushSync(() => bare!(false));
  if (alone) return ['the steps do not go'];
  for (const [name, y] of held) {
    const by = (without.get(name) ?? y) - y;
    if (Math.abs(by) > 1 && !(by > 0 && steps.bottom + by > room.bottom - 8)) return [`"${name}" of the line moves by ${by} px as the steps go, with ${room.bottom - steps.bottom} px under them`];
  }
  return [];
}

/** No figure and no unit of the values at the top is cut, however long it is, and none reaches into the next. */
export function valuesCut(grid = document.querySelector('.wl-value-grid')): string[] {
  const right = (e: Element) => { const r = document.createRange(); r.selectNodeContents(e); return r.getBoundingClientRect().right; };
  return [...grid?.querySelectorAll<HTMLElement>('.wl-value, .wl-lead-value:not(:has(.wl-lead-value__word))') ?? []].flatMap((value) => {
    const last = value.querySelector('[class$="__figure"]')?.lastElementChild, place = value.closest('li')!.getBoundingClientRect().right;
    const ends = [...value.querySelectorAll<HTMLElement>('[class$="__unit"], [class$="__word"], [class$="__sign"]')].some((e) => getComputedStyle(e).overflow !== 'visible' && right(e) > e.getBoundingClientRect().right + 0.5);
    return ends || (last && last.getBoundingClientRect().right > place + 1) ? [`the value "${value.textContent!.trim()}" is cut`] : [];
  });
}
/** What can be pressed for the stage stands once, and one button at most is filled. What opens a list is its own. */
function pressedOnce(): string[] {
  const all = [...document.querySelectorAll<HTMLElement>('.wl-app-shell__top [data-press], .wl-app-shell__said [data-press], .wl-app-shell__ask [data-press], .wl-line__steps [data-press]')].filter((b) => !/^(more|steps|net)\.|^dis\.values$/.test(b.dataset.press!) || b.dataset.press === 'more.cancel').filter((b) => b.checkVisibility());
  const names = all.map((b) => `${b.dataset.press} "${b.textContent!.trim()}"`), filled = all.filter((b) => b.matches('.wl-button--filled'));
  return [...new Set(names.filter((n, i) => names.indexOf(n) !== i))].map((n) => `${n} stands twice`).concat(filled.length > 1 ? [`${filled.length} filled buttons`] : []);
}

/** Beside its presses a question keeps room to be read: no column of single words. */
const roomless = (): string[] => (innerWidth <= 700 ? [] : [...document.querySelectorAll('.wl-app-shell__ask .wl-sentence__words')].filter((e) => e.getBoundingClientRect().width < 180 && e.getClientRects()[0].height > 60).map((e) => `"${e.textContent!.slice(0, 30)}" has no room beside its presses`));

/** The choice of the view covers nothing of the line, nothing lies over it, and on a phone each option has a finger's room. */
function viewsClear(): string[] {
  const choice = document.querySelector('.wl-line__views .wl-choice')?.getBoundingClientRect(), wrong: string[] = [];
  if (!choice) return [];
  for (const e of document.querySelectorAll('.wl-line text, .wl-line-node circle, .wl-line .wl-aircraft, .wl-wind-arrow__body, .wl-line__steps')) {
    const { left, right, top, bottom } = e.getBoundingClientRect();
    if (right > choice.left && left < choice.right && bottom > choice.top + 1 && top < choice.bottom - 1) wrong.push(`the choice of the view covers "${e.textContent!.trim() || e.getAttribute('class')}"`);
  }
  // What each takes from a finger, with the room around it that is not drawn.
  const reach = (e: Element) => { const { left, right, top, bottom } = e.getBoundingClientRect(), more = getComputedStyle(e, '::after'), by = (side: string) => (more.content === 'none' || more.position !== 'absolute' ? 0 : Math.min(0, parseFloat(more.getPropertyValue(side)) || 0)); return { left: left + by('left'), right: right - by('right'), top: top + by('top'), bottom: bottom - by('bottom') }; };
  const own = [...document.querySelectorAll('.wl-line__views [role="radio"]')].map(reach);
  for (const e of document.querySelectorAll('main :is(button, a, input, summary, [role="button"])')) {
    const box = reach(e), over = Math.max(...own.map((o) => (o.left < box.right - 1 && o.right > box.left + 1 ? Math.min(o.bottom, box.bottom) - Math.max(o.top, box.top) : 0)));
    if (!e.closest('.wl-line__views, [role="dialog"]') && box.right > box.left && over > 1) wrong.push(`the choice of the view takes ${Math.round(over)} px of "${e.getAttribute('aria-label') ?? e.textContent}"`);
  }
  for (const option of document.querySelectorAll('.wl-line__views [role="radio"]')) {
    const { left, width, top, bottom } = option.getBoundingClientRect(), hits = (y: number) => option.contains(document.elementFromPoint(left + width / 2, y));
    // In a low window the page is scrolled to it.
    if (bottom + 14 > document.querySelector('.wl-app-shell__stage')!.getBoundingClientRect().bottom) continue;
    let [up, down] = [(top + bottom) / 2, (top + bottom) / 2];
    if (!hits(up)) { wrong.push(`"${option.textContent}" is covered`); continue; }
    while (hits(up - 1)) up--;
    while (hits(down + 1)) down++;
    if (down - up + 1 < (innerWidth <= 700 ? 48 : 44)) wrong.push(`"${option.textContent}" has only ${down - up + 1} px for a finger`);
  }
  return wrong;
}

/** The page as it stands, for every stage. */
export function checkStage(): string[] {
  const wrong = [...shell('cruise', false), ...measure()], tops = (selector: string) => [...document.querySelectorAll(selector)].map((e) => e.getBoundingClientRect());
  afterPictures(eventMoves);
  afterPictures(notesMove);
  afterPictures(stepsMove);
  const labels = tops('.wl-value__label .wl-value__name'), lead = tops('.wl-lead-value__name')[0], small = labels[0];
  // The labels of a row stand on one line, a tag beside one or not.
  for (const a of labels) for (const b of labels) if (Math.abs(a.top - b.top) > 0.1 && Math.abs(a.top - b.top) < 12) wrong.push(`two labels of a row are ${Math.abs(a.top - b.top)} px apart`);
  if (window.innerWidth > 900 && lead && small && document.querySelector('.wl-value-grid:not(.wl-value-grid--row)') && Math.abs(lead.top - small.top) > 0.6) wrong.push(`the large value begins ${lead.top - small.top} px off the first row`);
  const values = tops('.wl-app-shell__values')[0], said = tops('.wl-app-shell__said')[0], figure = tops('.wl-lead-value')[0];
  if (values && said && figure && said.top - Math.max(values.bottom, figure.bottom) < 12) wrong.push('the sentence stands tight under the values');
  if (document.querySelector('.wl-app-shell__foot') && !document.querySelector('.wl-weather-block')) wrong.push('a foot without content takes room');
  wrong.push(...valuesCut(), ...pressedOnce(), ...roomless(), ...footApart(), ...viewsClear(), ...readable(), ...arrowsSeen());
  for (const word of document.querySelectorAll('.wl-digits__word')) if (parseFloat(getComputedStyle(word).fontSize) > 14) wrong.push('"about" is as large as the time');
  return wrong;
}
