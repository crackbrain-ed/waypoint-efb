// The page before a flight: where to, the boxes of the form with their lists, the case that stands before Dispatch, and Dispatch. It draws
// what stage/form.ts gives, and the last flights under it.
import { useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { useAirport } from '../../airports.ts';
import { keptOpen, type FormBox, type FormLine, type FormLink } from '../../stage/form.ts';
import { eventTexts, linkWords } from '../../stage/events.ts';
import { aroundForm } from '../../stage/formLine.ts';
import { endsOf } from '../../stage/light.ts';
import { useTools } from '../../tools.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Greeting } from '../../ui/base/Greeting.tsx';
import { Icon } from '../../ui/base/Icon.tsx';
import { LeadValue } from '../../ui/base/LeadValue.tsx';
import { hasPresses, StepNote, type StepPress } from '../../ui/base/StepNote.tsx';
import { ValueGrid } from '../../ui/base/ValueGrid.tsx';
import { WorkingRing } from '../../ui/base/WorkingRing.tsx';
import { Choice, type Option } from '../../ui/form/Choice.tsx';
import { SelectBox } from '../../ui/form/SelectBox.tsx';
import { FlightList } from '../../ui/data/FlightList.tsx';
import { SetBy } from '../../ui/form/SetBy.tsx';
import { WhereTo } from '../../ui/form/WhereTo.tsx';
import { Foot, Pictures, useShown, type Airport } from '../../ui/lib/airports.tsx';
import { skylineOf } from '../../ui/lib/skyline.ts';
import { Line } from '../../ui/line/Line.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { NetState } from '../../ui/shell/NetState.tsx';
import { Between } from '../../ui/weather/Between.tsx';
import { useLineDrawing } from '../aircraftDrawing.ts';
import { Head } from '../Frame.tsx';
import { LineLink } from '../outside.tsx';
import { SkyOf } from '../PageSky.tsx';
import type { PageProps } from '../registry.ts';
import { drawSentence, sentenceProps } from '../stageParts.tsx';
import { StartContext } from '../../startView.ts';
import { eventLines } from './footEvents.tsx';
import { stepWords, underStop } from './steps.ts';
import { useBefore } from './useBefore.ts';

const WORDS = { close: 'Close', reading: 'Reading the list.', none: 'Nothing fits.', most: 'Type to find more.', count: (rows: number) => (rows === 1 ? '1 row' : `${rows} rows`) };
const MODES = { label: 'Weather as', brief: 'Briefing', press: 'wx.side' } as const;
/** With so many boxes the network is the last of their one row, and who controls stands under it. */
const BESIDE = 4;
type Held = ReturnType<typeof useBefore>;

function Box({ box: now, held }: { box: FormBox; held: Held }) {
  const [opened, setOpened] = useState(false), before = useRef<FormBox | null>(null), asked = useRef<{ at: string | null; ran: boolean } | null>(null);
  const { at = null, runs = false } = now.reading ?? {}, came = asked.current !== null && !runs && at !== asked.current.at, box = opened && !came ? keptOpen(before.current, now) : now;
  useEffect(() => {
    if (!opened || box === now) before.current = opened ? now : null;
    // The press is answered by the reading that follows it, also where that brought nothing: a later one is not the pilot's.
    if (asked.current) { if (!opened || came || (asked.current.ran && !runs)) asked.current = null; else if (runs) asked.current.ran = true; }
  });
  const { airports, free, search, again, failed, notes, wire, id, first, reading, ...drawn } = box, fails = failed && { ...failed, onAgain: () => held.again(box) };
  return (
    <SelectBox {...drawn} onOpen={(open) => { setOpened(open); if (open) held.opened(box); }} words={WORDS} wire={{ value: wire, notes, marks: 'pre.events' }} first={first && { ...first, onPress: held.first }} onPick={(to) => held.pick(box, to)} failed={fails}
      search={search ? { hint: search, ...(airports && { onSearch: held.airports, failed: 'The airports were not read.', press: 'fly.airports.find' }) } : undefined}
      free={free && { check: held.checks[free], onTake: (text) => held.take(box, text) }} again={again && { said: again.text, text: again.link, name: again.name, press: again.press, onAgain: () => { asked.current = { at, ran: false }; held.again(box); } }} />
  );
}

const Under = ({ line: { text, wire, act, work, tone, links }, onPress }: { line: FormLine; onPress: (link: FormLink) => void }) => (
  <div className="wl-page-before__line" data-align="note" data-tone={tone} data-links={links.length} data-linked={links.length > 0 ? (text ? 'after' : 'alone') : undefined}>
    {work && <WorkingRing icon="search" work />}{tone && <Icon name="needs-you" size={18} />}
    {text && <span role={work ? 'status' : undefined} data-v={wire} data-act={act}>{text}</span>}
    {links.length > 0 && <span className="wl-page-before__links">{links.map((l) => <LineLink key={l.text} link={l} onPress={onPress} />)}</span>}
  </div>
);

function Form({ held, props: { told, lost, place, nav, still } }: { held: Held; props: PageProps }) {
  const { form, fly, names } = held, { sentence, dispatch, way, nets, set, ideas } = form;
  const from = useAirport(form.from), to = useAirport(form.to), { type, head, net, picture, between, heights, foot, activity, steps, flight } = aroundForm({ s: told, fly, form, apps: held.apps, ends: endsOf(told, from, to), town: (code) => names(code).town });
  const drawing = useLineDrawing(type), key = JSON.stringify(foot);
  const airports = useMemo(() => foot.map((a): Airport => ({ ...a, drawing: skylineOf(a.icao).slice('sky-'.length) })), [key]);
  const own = (l: FormLink): StepPress => ({ press: l.press, label: l.text, icon: l.icon, disabled: lost || (!!held.asking && held.asking !== l.press), busy: held.asking === l.press, onPress: () => held.press(l) });
  const question = form.case?.found, note = question && { filled: form.case!.press && own(form.case!.press), outs: { on: question.links.map(own) } };
  // What is left of the last flight is asked beside the form: its presses stand under its words, and Dispatch alone at the edge.
  const left = form.case?.id === 'unsent' || form.case?.id === 'stillConnected', plain = (l: FormLink): StepPress => ({ press: l.press, label: l.text, icon: l.icon, disabled: l.disabled, onPress: () => held.press(l) });
  const { shown, phone } = useShown(airports, true), said = sentence && !form.greets && (note ? <StepNote {...sentenceProps(sentence, lost)} {...note} rows={question!.rows} part="words" /> : left ? <StepNote {...sentenceProps(sentence, lost)} below filled={form.case!.press && plain(form.case!.press)} outs={{ on: form.more.map(plain) }} /> : drawSentence(sentence, lost));
  // The way to fly there all the same stands with the sentence that names it, beside the large field there is no room on a tablet.
  const alone = way?.press === 'fly.ownRoute', on = way && <Button kind={dispatch || form.case?.press ? 'link' : 'filled'} press={way.press} onPress={() => held.press(way)}>{way.text}</Button>;
  const more = left ? [] : form.more.map((l) => <Button key={l.text} kind="link" press={l.press} disabled={l.disabled} onPress={() => held.press(l)}>{l.text}</Button>);
  const ask = note ? hasPresses(note, phone) && <StepNote {...note} part="presses" /> : !left && form.case?.press && <Button icon={form.case.press.icon} press={form.case.press.press} disabled={form.case.press.disabled} onPress={() => held.press(form.case!.press!)}>{form.case.press.text}</Button>;
  // On a phone the window of a jumpseat and reading again after it stand side by side: a row more would scroll.
  const pair = phone && form.case?.id === 'jumpseat' && !!ask && more.length === 1;
  const start = dispatch && <Button kind={dispatch.opens || dispatch.quiet ? 'quiet' : 'filled'} icon="play" press={dispatch.opens ? 'fly.missing' : 'fly.dispatch'} busy={dispatch.busy} disabled={dispatch.disabled} onPress={held.dispatch}>Dispatch</Button>;
  const lead: ReactNode = form.first
    ? <WhereTo before={form.from ? `${form.from} to` : 'To'} hint="where?" label="Where to" wire="pre.to" press="fly.pick.where" value={form.typed} onCode={held.where} onChange={held.typed}
      ideas={ideas ? { label: ideas.label, codes: ideas.codes, wire: 'pre.ideas', name: (code) => [`Fly to ${code}`, ideas.towns[ideas.codes.indexOf(code)]].filter(Boolean).join(', ') } : undefined} />
    : form.title && <ValueGrid lead={<LeadValue word wire="pre.to" figure={form.title!} />} />, { recent } = held;
  const across = useContext(StartContext)?.events, toEvents = (airport: string | null) => { if (!fly.busy) across?.open(flight, airport); }, its = form.case, small = underStop(steps, phone, sentence?.text);
  // The event at an airport of the flight has a line of its own: the link to the page does not say it again.
  const eventsLink = linkWords(fly.events, fly.served, flight, eventTexts(form.lines));
  // Who controls stands under the network where that is the fifth in the boxes' row.
  const beside = (!!nets && form.boxes.length === BESIDE) || undefined, atc = form.lines.filter((l) => l.atc).map((one) => <Under key={one.key} line={one} onPress={held.press} />);
  // On a phone the links alone that come first stand in the row of the link to the events.
  const notes = form.lines.filter((l) => !l.atc), until = notes.findIndex((l) => l.text), joined = phone && !form.nothingSet ? notes.slice(0, until < 0 ? notes.length : until) : [];
  return (
    <div className="wl-root" data-act={form.act ?? undefined}>
      <AppShell title="Fly" place={place} nav={nav} sky={heights ? <SkyOf heights={heights} /> : undefined} header={<Head told={told} lost={lost} chosen={head} net={net && <NetState {...net} />} />}
        stage={{
          before: true, long: !left && [form.case?.press, ...form.more].some((l) => /\S{11}/.test(l?.text ?? '')), values: <>{form.greets && sentence && <Greeting wire="pre.hello" second={sentence.second}>{sentence.text}</Greeting>}{lead}</>,
          sentence: said && (way?.press === 'plg.toPlugins' ? <div data-v="plg.need">{said}</div> : alone ? <div className="wl-page-before__ask">{said}{on}{form.beside && <LineLink link={form.beside} onPress={held.press} />}</div> : its?.wire ? <div data-v={its.wire}>{said}</div> : form.beside ? <div className="wl-page-before__ask" data-near>{said}<LineLink link={form.beside} onPress={held.press} /></div> : said),
          actions: ((dispatch || way) && !alone || more.length > 0 || ask) && <>
            {note ? ask : (ask || start) && <div className="wl-app-shell__pair" data-one={!pair || undefined}>{ask}{pair && more}{start}</div>}
            {!alone && on}
            {!pair && more}
          </>,
          boxes: <>
            {form.boxes.map((box) => (box.id === 'way' ? <div className="wl-page-before__way" data-wide={form.boxes.length % 2 === 1} key={box.id}><Box box={box} held={held} /></div> : <Box key={box.id} box={box} held={held} />))}
            {nets && <div className="wl-page-before__net" data-v="pre.net"><Choice boxed label="Network" press="fly.pick.net" options={nets.options as [Option, Option]} value={nets.value} disabled={nets.disabled} onPick={held.network} /></div>}
          </>,
          set: <>
            <div className="wl-page-before__under" data-beside={beside}>
              {held.looking && <Under line={{ key: 'sessions', text: 'Looking whether you are signed in', act: 'act.sessions', work: true, links: [] }} onPress={held.press} />}
              {(!phone || set) && <div className="wl-page-before__set" data-v={phone ? undefined : 'evt.link'}><SetBy by={set?.by ?? ''} facts={set?.facts.map((f) => ({ ...f, wire: 'pre.set' })) ?? []} events={phone ? undefined : eventsLink} press="evt.open" onEvents={() => toEvents(null)} disabled={fly.busy} /></div>}
              {/* On a phone it stands beside the link to a plan, so that Dispatch is in the first screen. */}
              {phone && <div className="wl-page-before__line" data-align="note" data-linked="alone" data-row data-v="evt.link"><span className="wl-page-before__links"><Button kind="link" press="evt.open" disabled={fly.busy} onPress={() => toEvents(null)}>{eventsLink}</Button>{joined.flatMap((l) => l.links).map((l) => <LineLink key={l.text} link={l} onPress={held.press} />)}</span></div>}
              {form.nothingSet && <p className="wl-page-before__line" data-align="note">{form.nothingSet}</p>}
              {notes.slice(joined.length).map((one) => <Under key={one.key} line={one} onPress={held.press} />)}
              {!beside && atc}
            </div>
            {beside && atc}
          </>,
          line: drawing !== undefined && <Line model={picture.model} label={picture.label} list={picture.list} drawing={drawing} still={still} activity={activity} steps={small && { ...small, steps: small.steps.map(({ name, state }) => ({ name, state })), words: stepWords }} />, tight: !!small,
          [recent.says && !small && !phone ? 'free' : 'below']: (
            <section className="wl-page-before__recent" data-v="pre.recent" aria-labelledby="before-recent">
              <h2 className="wl-page-before__label" id="before-recent">Recent flights</h2>
              {recent.says ? <p className="wl-page-before__line" data-align="note">{recent.says}</p> : <><FlightList rows={recent.rows} press="log.open" onOpen={held.open} /><div><Button kind="link" press="fly.recent.all" onPress={() => held.press({ press: 'fly.recent.all', text: '' })}>All flights</Button></div></>}
            </section>
          ),
          ...(shown.length > 0 && {
            foot: <Foot airports={shown} phone={phone} ground form modes={MODES} wire="wx.brief" event={eventLines(fly.events, flight, fly.identity?.name ?? null, toEvents, fly.busy)} of={() => ({ mode: 'brief', onMode: () => {} })} />, pictures: <Pictures airports={shown} phone={phone} still={still} />,
          }),
          between: between && <div data-v="pre.mid"><Between {...between} /></div>,
        }} />
    </div>
  );
}

export default function Before(props: PageProps) {
  // The names in its sentences come with the catalogue, after the first picture.
  useTools();
  return <Form held={useBefore(props)} props={props} />;
}
