import { Button } from '../../base/Button.tsx';
import { Greeting } from '../../base/Greeting.tsx';
import { Icon } from '../../base/Icon.tsx';
import { LeadValue } from '../../base/LeadValue.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { hasPresses, StepNote, type StepPress, type StepRow } from '../../base/StepNote.tsx';
import { ValueGrid } from '../../base/ValueGrid.tsx';
import { WorkingRing } from '../../base/WorkingRing.tsx';
import { Choice, type Option } from '../../form/Choice.tsx';
import { EventLine, type EventLineProps } from '../../data/EventLine.tsx';
import { FlightList, type ListedFlight } from '../../data/FlightList.tsx';
import { SelectBox, type SelectOption } from '../../form/SelectBox.tsx';
import { SetBy } from '../../form/SetBy.tsx';
import { WhereTo } from '../../form/WhereTo.tsx';
import { Foot, Pictures, useShown, type Airport } from '../../lib/airports.tsx';
import type { Step, StepsWords } from '../../line/StepsUnder.tsx';
import type { LinePicture } from '../../line/geometry.ts';
import { Line } from '../../line/Line.tsx';
import { AppShell } from '../../shell/AppShell.tsx';
import { Banner, type BannerProps } from '../../shell/Banner.tsx';
import { Header } from '../../shell/Header.tsx';
import { NavRail, type Place } from '../../shell/NavRail.tsx';
import { NetState, type NetStateProps } from '../../shell/NetState.tsx';
import { SkyGround, type SkyColour } from '../../shell/SkyGround.tsx';
import { Between } from '../../weather/Between.tsx';
import { keptSizes } from '../keptSizes.ts';
import { clockInHead, moreInBar, moreInHead } from '../more.tsx';
import { Over } from '../over.ts';
import { eventsFree } from '../weather.tsx';
import { Opens } from '../Opens.tsx';
import { AIRLINER } from '../plane.ts';
import { check as shell } from './AppShell.tsx';
import { useContext, useEffect, type ComponentProps } from 'react';
import scenes from '../../../../../../design-system/line/scenes/before.json';

/**
 * The page before a flight, from data that was worked out once: `first` with nothing chosen, `ready`, `craft`, `flights` and `ways` with a list
 * open, `noFlight` for an airport the airline has no flight to, `own`, `plan`, `free`, `off` with a plugin off, `device` on a phone. The cases
 * before Dispatch have a view each, from `signedOut` to `same`; `apps` and those after it have the line about newer versions of the apps, and `recent` has the last flights under the first screen.
 * pages/fly/beforeScene.test.ts holds the data to the page.
 */
interface Box { id: string; label: string; press: string; wire: string; notes?: string; icon?: string; value?: { id: string; text: string; second?: string; unit?: string }; placeholder: string; options: SelectOption[]; explain?: string; search?: string; first?: { label: string; ways: { id: string; text: string; name?: string; on: boolean; press: string }[] }; free?: string; need?: true; disabled?: true; empty?: string; again?: { text?: string; link?: string; press: string; name: string } }
interface Under { key: string; text: string; wire?: string; work?: true; tone?: string; atc?: true; links: Link[] }
interface Link { press: string; text: string; icon?: string; disabled?: true; args?: object; href?: string; name?: string }
interface Drawn {
  /** The line over the head, where one stands there. */
  banner?: Omit<BannerProps, 'actions'> & { actions: { text: string; press: string }[] };
  places: Place[]; place: 'pc' | 'device'; open: string | null; header: { callsign?: string; from?: string; to?: string; free?: string; meta?: string; clock: string }; net: NetStateProps | null;
  form: {
    first: boolean; greets: boolean; typed: string; from: string | null; to: string | null; sentence: { tone: 'plain'; icon: string | null; text: string; second?: string; tag?: string } | null; beside?: Link; title: string | null; case: { id: string; wire?: string; press: Link | null; found?: { rows: StepRow[]; links: Link[] } } | null; act: string | null; boxes: Box[]; nets: { options: [Option, Option]; value: string } | null;
    dispatch: { opens: string | null; busy: boolean; disabled: boolean; quiet?: true } | null; way: Link | null; more: Link[]; set: { by: string; facts: { word?: string; value: string }[] } | null; nothingSet: string | null; ideas: { label: string; codes: string[]; towns: (string | null)[] } | null; lines: Under[];
  };
  recent: { rows: ListedFlight[]; says: string | null }; activity: ComponentProps<typeof Line>['activity']; steps: Record<'wide' | 'phone', { under: string; steps: Step[]; work: boolean; before?: string; after?: string; words: StepsWords }> | null;
  line: LinePicture; label: string; list: string[]; sky: Record<'dark' | 'light', { left: SkyColour; middle: SkyColour; right: SkyColour; tone: SkyColour } | null> | null; between: { nm: string | null; time: string | null } | null; airports: Airport[]; link: string; events: Record<'from' | 'to', EventLineProps['event'] | null>;
}
const all = scenes as unknown as Record<string, Drawn>, none = () => {};
export const views = ['signedOut', 'asks', 'notices', 'noticesWays', 'switchedUnlooked', 'unsent', 'unsentOff', 'unsentOwn', 'unsentAway', 'unsentByHand', 'otherPlan', 'back', 'backNone', 'backReading', 'backUnsent', 'backJump', 'jump', 'jumpTo', 'jumping', 'jumpFailed', 'looking', 'signsIn', 'proven', 'asked', 'noPlan', 'stays', 'unread', 'connected', 'parked', 'byHand', 'account', 'accountPlan', 'unknownWay', 'same', 'jumpSeveral', 'jumpPage', 'jumpNoWindow', 'jumpLimit', 'noFlights', 'jumpNoFlights', 'jumpLongName', 'signedOutFlights', 'asksFlights', 'limitFlights', 'signedOutCraft', 'limitCraft', 'reading', 'recent', 'first', 'ready', 'craft', 'flights', 'hour', 'ways', 'noFlight', 'own', 'plan', 'free', 'events', 'eventsJump', 'offAirline', 'off', 'device', 'apps', 'appsOne', 'appsPhone', 'appsThree'];
export const kept = keptSizes.before;

const WORDS = { close: 'Close', reading: 'Reading the list.', none: 'Nothing fits.', most: 'Type to find more.', count: (rows: number) => (rows === 1 ? '1 row' : `${rows} rows`) };
function Drawing({ box: { search, free, again, notes, wire, id, first, ...box } }: { box: Box }) {
  return <SelectBox {...box} words={WORDS} wire={{ value: wire, notes, marks: 'pre.events' }} first={first && { ...first, onPress: none }} onPick={none} search={search ? { hint: search, ...((id === 'from' || id === 'to') && { press: 'fly.airports.find' }) } : undefined}
    free={free ? { check: () => null, onTake: none } : undefined} again={again && { said: again.text, text: again.link, name: again.name, press: again.press, onAgain: none }} />;
}

export default function Scene({ view = 'first' }: { view?: string }) {
  const { places, place, open, header: { from, to, free, ...header }, net, form, line, label, list, between, airports, sky: skies, recent, activity, steps, link, events, banner } = all[view], { sentence, dispatch, way, nets, set, ideas } = form;
  const sky = skies && skies[document.documentElement.getAttribute('data-wl-theme') === 'light' ? 'light' : 'dark'], { shown, phone } = useShown(airports, true), its = form.case, small = steps && steps[phone ? 'phone' : 'wide'];
  // The rows are under the first screen: their picture is of the page scrolled to its end.
  useEffect(() => {
    if (view !== 'recent') return;
    // The pictures are taken in one page of many sizes, and the form takes its height a moment later.
    const stage = document.querySelector('.wl-app-shell__stage')!, down = () => { stage.scrollTop = stage.scrollHeight; }, sizes = new ResizeObserver(down);
    down();
    sizes.observe(stage);
    for (const part of stage.children) sizes.observe(part);
    return () => sizes.disconnect();
  }, [view]);
  const eventAt = (end: 'from' | 'to') => events[end] && <EventLine event={events[end]} opens="opens Events" wire="evt.foot" press="evt.open" onOpen={none} />;
  const over = useContext(Over), alone = way?.press === 'fly.ownRoute', on = way && <Button kind={dispatch || its?.press ? 'link' : 'filled'} press={way.press} onPress={none}>{way.text}</Button>;
  const left = its?.id === 'unsent' || its?.id === 'stillConnected', more = left ? [] : form.more.map((l) => <Button key={l.text} kind="link" press={l.press} disabled={l.disabled} onPress={none}>{l.text}</Button>);
  const own = (l: Link): StepPress => ({ press: l.press, label: l.text, icon: l.icon, disabled: false, busy: false, onPress: none }), question = its?.found, note = question && { filled: its!.press && own(its!.press), outs: { on: question.links.map(own) } };
  const ask = note ? hasPresses(note, phone) && <StepNote {...note} part="presses" /> : !left && form.case?.press && <Button icon={form.case.press.icon} press={form.case.press.press} disabled={form.case.press.disabled} onPress={none}>{form.case.press.text}</Button>;
  // On a phone the window of a jumpseat and reading again after it stand side by side: a row more would scroll.
  const pair = phone && form.case?.id === 'jumpseat' && !!ask && more.length === 1;
  const told = sentence && { tone: sentence.tone, icon: sentence.icon ?? undefined, tag: sentence.tag, second: sentence.second }, said = sentence && !form.greets && (note ? <StepNote {...told!} {...note} rows={question!.rows} part="words">{sentence.text}</StepNote> : left ? <StepNote {...told!} below filled={its!.press && own(its!.press)} outs={{ on: form.more.map(own) }}>{sentence.text}</StepNote> : <Sentence {...told!}>{sentence.text}</Sentence>);
  const start = dispatch && <Button kind={dispatch.opens || dispatch.quiet ? 'quiet' : 'filled'} icon="play" press={dispatch.opens ? 'fly.missing' : 'fly.dispatch'} busy={dispatch.busy} disabled={dispatch.disabled} onPress={none}>Dispatch</Button>;
  const linked = (l: Link) => (l.href ? <a key={l.text} className="wl-button wl-button--link" href={`https://${l.href}`} target="_blank" rel="noopener noreferrer" aria-label={l.name} data-press={l.press}>{l.text}</a> : <Button key={l.text} kind="link" press={l.press} name={l.name} disabled={l.disabled} onPress={none}>{l.text}</Button>);
  const under = ({ key, text, wire, work, tone, links }: Under) => (
    <div className="wl-page-before__line" data-align="note" data-tone={tone} data-links={links.length} data-linked={links.length > 0 ? (text ? 'after' : 'alone') : undefined} key={key}>
      {work && <WorkingRing icon="search" work />}{tone && <Icon name="needs-you" size={18} />}{text && <span role={work ? 'status' : undefined} data-v={wire}>{text}</span>}
      {links.length > 0 && <span className="wl-page-before__links">{links.map(linked)}</span>}
    </div>
  );
  const beside = (!!nets && form.boxes.length === 4) || undefined, atc = form.lines.filter((l) => l.atc).map(under);
  // On a phone the links alone that come first stand in the row of the link to the events.
  const notes = form.lines.filter((l) => !l.atc), until = notes.findIndex((l) => l.text), joined = phone && !form.nothingSet ? notes.slice(0, until < 0 ? notes.length : until) : [];
  const drawn = (
    <div className="wl-root">
      <AppShell title="Fly" place={place} nav={<NavRail places={places} value="fly" onPick={none} press="nav.place" label="Places" mark="wayPoint" more={moreInBar} />} sky={sky ? <SkyGround colors={[sky.left, sky.middle, sky.right]} ground={sky.tone} {...over} /> : undefined}
        banner={banner && <Banner {...banner} actions={banner.actions.map((a) => ({ ...a, onPress: none }))} />}
        header={<Header {...header} old={false} clockMore={clockInHead} more={moreInHead} route={from && to ? <><b>{from}</b> to <b>{to}</b></> : free} net={net && <NetState {...net} />} />}
        stage={{
          before: true, long: !left && [form.case?.press, ...form.more].some((l) => /\S{11}/.test(l?.text ?? '')), values: <>{form.greets && sentence && <Greeting wire="pre.hello" second={sentence.second}>{sentence.text}</Greeting>}{form.first
            ? <WhereTo before={form.from ? `${form.from} to` : 'To'} hint="where?" label="Where to" wire="pre.to" press="fly.pick.where" value={form.typed} onCode={none} onChange={none} ideas={ideas ? { label: ideas.label, codes: ideas.codes, wire: 'pre.ideas', name: (code) => [`Fly to ${code}`, ideas.towns[ideas.codes.indexOf(code)]].filter(Boolean).join(', ') } : undefined} />
            : form.title && <ValueGrid lead={<LeadValue word wire="pre.to" figure={form.title} />} />}</>,
          sentence: said && (way?.press === 'plg.toPlugins' ? <div data-v="plg.need">{said}</div> : alone ? <div className="wl-page-before__ask">{said}{on}{form.beside && <Button kind="link" press={form.beside.press} onPress={none}>{form.beside.text}</Button>}</div> : its?.wire ? <div data-v={its.wire}>{said}</div> : form.beside ? <div className="wl-page-before__ask" data-near>{said}<Button kind="link" press={form.beside.press} onPress={none}>{form.beside.text}</Button></div> : said),
          actions: ((dispatch || way) && !alone || more.length > 0 || ask) && <>
            {note ? ask : (ask || start) && <div className="wl-app-shell__pair" data-one={!pair || undefined}>{ask}{pair && more}{start}</div>}
            {!alone && on}
            {!pair && more}
          </>,
          boxes: <>
            {form.boxes.map((box) => (box.id === 'way' ? <div className="wl-page-before__way" data-wide={form.boxes.length % 2 === 1} key={box.id}><Drawing box={box} /></div> : <Drawing key={box.id} box={box} />))}
            {nets && <div className="wl-page-before__net" data-v="pre.net"><Choice boxed label="Network" press="fly.pick.net" options={nets.options} value={nets.value} onPick={none} /></div>}
          </>,
          set: <>
            <div className="wl-page-before__under" data-beside={beside}>
              {(!phone || set) && <div className="wl-page-before__set" data-v={phone ? undefined : 'evt.link'}><SetBy by={set?.by ?? ''} facts={set?.facts.map((f) => ({ ...f, wire: 'pre.set' })) ?? []} events={phone ? undefined : link} press="evt.open" onEvents={none} /></div>}
              {phone && <div className="wl-page-before__line" data-align="note" data-linked="alone" data-row data-v="evt.link"><span className="wl-page-before__links"><Button kind="link" press="evt.open" onPress={none}>{link}</Button>{joined.flatMap((l) => l.links).map(linked)}</span></div>}
              {form.nothingSet && <p className="wl-page-before__line" data-align="note">{form.nothingSet}</p>}
              {notes.slice(joined.length).map(under)}
              {!beside && atc}
            </div>
            {beside && atc}
          </>,
          line: <Line model={line} label={label} list={list} drawing={AIRLINER} activity={activity} steps={small} />, tight: !!small,
          [recent.says && !small && !phone ? 'free' : 'below']: (
            <section className="wl-page-before__recent" data-v="pre.recent" aria-labelledby="before-recent">
              <h2 className="wl-page-before__label" id="before-recent">Recent flights</h2>
              {recent.says ? <p className="wl-page-before__line" data-align="note">{recent.says}</p> : <><FlightList rows={recent.rows} press="log.open" onOpen={none} /><div><Button kind="link" press="fly.recent.all" onPress={none}>All flights</Button></div></>}
            </section>
          ),
          ...(shown.length > 0 && { foot: <Foot airports={shown} phone={phone} ground form modes={{ label: 'Weather as', brief: 'Briefing', press: 'wx.side' }} wire="wx.brief" event={{ from: eventAt('from'), to: eventAt('to') }} of={() => ({ mode: 'brief', onMode: none })} />, pictures: <Pictures airports={shown} phone={phone} still /> }),
          between: between && <div data-v="pre.mid"><Between {...between} /></div>,
        }} />
    </div>
  );
  return open ? <Opens press={`.wl-select-box[data-press="${open}"]`}>{drawn}</Opens> : drawn;
}

/** Nothing leaves its place, the event in the foot has its whole name, and Dispatch can be reached without scrolling wherever it stands. A list lies over the places while it is open, and the ten fields of an own route scroll on a phone. */
export function check(): string[] {
  const listed = !!document.querySelector('[role="listbox"]'), phone = innerWidth <= 700;
  // Under one row of boxes the link to the events alone is no part the line has to follow.
  // The last flights begin where the first screen ends, so it scrolls by them alone. With one row of boxes the line keeps its place.
  const wrong = shell('booking', false).filter((w) => !(listed && w.endsWith('is covered')) && !w.endsWith('px are cut off') && !(w.endsWith('right under the form') && !document.querySelector('.wl-set-by p, .wl-page-before__under .wl-page-before__line:not([data-v="evt.link"])'))), send = [...document.querySelectorAll('[data-press="fly.dispatch"], [data-press="fly.missing"]')][0]?.getBoundingClientRect();
  for (const name of document.querySelectorAll('.wl-event-line__name')) if (name.scrollWidth > name.clientWidth) wrong.push(`the event "${name.textContent}" is cut in the foot`);
  wrong.push(...eventsFree());
  for (const b of document.querySelectorAll('.wl-step-note__outs .wl-button')) if (b.getBoundingClientRect().height < 44) wrong.push(`"${b.textContent}" is too small for a finger`);
  const [field, side] = ['.wl-where-to__route', '.wl-app-shell__side'].map((s) => document.querySelector(s)?.getBoundingClientRect());
  if (field && side && field.right > side.left && field.bottom > side.top && field.top < side.bottom) wrong.push('a press lies over the field for where to');
  const [stage, below, word] = ['.wl-app-shell__stage', '.wl-app-shell__below', '.wl-lead-value__word, .wl-lead-value__figure'].map((s) => document.querySelector(s)), starts = below ? below.getBoundingClientRect().top + stage!.scrollTop - stage!.getBoundingClientRect().top : stage!.clientHeight;
  // Without flights under it a page in a window of a PC or a tablet has nothing to scroll to. A sentence over the form with its presses takes its own room.
  if (!below && !document.querySelector('.wl-step-note__under') && innerWidth >= 1000 && innerHeight >= 760 && stage!.scrollHeight > stage!.clientHeight) wrong.push(`the page scrolls by ${stage!.scrollHeight - stage!.clientHeight} px with nothing under it`);
  if (starts < stage!.clientHeight - 0.5 || (!phone && starts > stage!.clientHeight + 0.5)) wrong.push(`the last flights begin at ${starts}, and the first screen ends at ${stage!.clientHeight}`);
  if (word && word.scrollWidth > word.clientWidth + 1) wrong.push('the route is cut');
  const room = document.querySelector('.wl-line')?.getBoundingClientRect();
  for (const text of document.querySelectorAll('.wl-line-node text')) { const at = text.getBoundingClientRect(); if (at.width && (at.left < room!.left || at.right > room!.right)) wrong.push(`"${text.textContent}" is cut on the line`); }
  const way = document.querySelector('.wl-page-before__way .wl-select-box__value');
  if (way && way.scrollWidth > way.clientWidth + 1) wrong.push('the way to fly is cut');
  for (const link of document.querySelectorAll('.wl-page-before__line button')) { const text = document.createRange(); text.selectNodeContents(link); const at = text.getBoundingClientRect(), room = link.getBoundingClientRect(); if (at.left < room.left - 1 || at.right > room.right + 1 || room.right > innerWidth) wrong.push(`${link.textContent} runs out of its place`); if (new Set([...text.getClientRects()].map((r) => Math.round(r.top))).size > 1) wrong.push(`${link.textContent} is broken into lines`); }
  const by = stage!.scrollTop;
  if (send && (send.bottom + by > innerHeight || send.right > innerWidth || send.top + by < 0)) wrong.push(`Dispatch is out of the window: ${send.top + by} to ${send.bottom + by}`);
  return wrong;
}
