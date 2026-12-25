// The page before a flight: where to, the boxes of the form with their lists, and Dispatch. It draws what stage/form.ts gives. A case that is
// not built here yet has the page of today.
import { useMemo, type ReactNode } from 'react';
import { useAirport } from '../../airports.ts';
import type { FormBox, FormLine } from '../../stage/form.ts';
import { aroundForm } from '../../stage/formLine.ts';
import { endsOf } from '../../stage/light.ts';
import { HeldFly } from '../../startView.ts';
import { useTools } from '../../tools.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Greeting } from '../../ui/base/Greeting.tsx';
import { Icon } from '../../ui/base/Icon.tsx';
import { LeadValue } from '../../ui/base/LeadValue.tsx';
import { ValueGrid } from '../../ui/base/ValueGrid.tsx';
import { WorkingRing } from '../../ui/base/WorkingRing.tsx';
import { Choice, type Option } from '../../ui/form/Choice.tsx';
import { SelectBox } from '../../ui/form/SelectBox.tsx';
import { SetBy } from '../../ui/form/SetBy.tsx';
import { WhereTo } from '../../ui/form/WhereTo.tsx';
import { Foot, Pictures, useShown, type Airport } from '../../ui/lib/airports.tsx';
import { skylineOf } from '../../ui/lib/skyline.ts';
import { Line } from '../../ui/line/Line.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { NetState } from '../../ui/shell/NetState.tsx';
import { Between } from '../../ui/weather/Between.tsx';
import { useAircraftDrawing } from '../aircraftDrawing.ts';
import { Head } from '../Frame.tsx';
import { SkyOf } from '../PageSky.tsx';
import type { PageProps } from '../registry.ts';
import { drawSentence } from '../stageParts.tsx';
import { useBefore } from './useBefore.ts';

const WORDS = { close: 'Close', reading: 'Reading the list.', none: 'Nothing fits.', most: 'Type to find more.', count: (rows: number) => (rows === 1 ? '1 row' : `${rows} rows`) };
const MODES = { label: 'Weather as', brief: 'Brief', press: 'wx.side' } as const;
type Held = ReturnType<typeof useBefore>;

function Box({ box, held }: { box: FormBox; held: Held }) {
  const { airports, free, search, again, failed, notes, wire, id, ...drawn } = box, fails = failed && { ...failed, onAgain: () => held.again(box) };
  return (
    <SelectBox {...drawn} words={WORDS} wire={{ value: wire, notes }} onPick={(to) => held.pick(box, to)} failed={fails}
      search={search ? { hint: search, ...(airports && { onSearch: held.airports, failed: 'The airports could not be read.', press: 'fly.airports.find' }) } : undefined}
      free={free && { check: held.checks[free], onTake: (text) => held.take(box, text) }} again={again && { said: again.text, text: again.link, name: again.name, press: again.press, onAgain: () => held.again(box) }} />
  );
}

const Under = ({ line: { text, wire, act, work, tone, links }, onPress }: { line: FormLine; onPress: (id: string) => void }) => (
  <div className="wl-page-before__line" data-tone={tone} data-said={!!text}>
    {work && <WorkingRing icon="search" work />}{tone && <Icon name="needs-you" size={18} />}
    {text && <span className="wl-page-before__text" role={work ? 'status' : undefined} data-v={wire} data-act={act}>{text}</span>}
    {links.map((l) => <Button key={l.press} kind="link" press={l.press} onPress={() => onPress(l.press)}>{l.text}</Button>)}
  </div>
);

function Form({ held, props: { told, lost, place, nav, still } }: { held: Held; props: PageProps }) {
  const { form, fly, names } = held, { sentence, dispatch, way, nets, set, ideas } = form;
  const from = useAirport(form.from), to = useAirport(form.to), { type, head, net, picture, between, heights, foot } = aroundForm({ s: told, fly, form, apps: held.apps, ends: endsOf(told, from, to), town: (code) => names(code).town });
  const drawing = useAircraftDrawing(type), key = JSON.stringify(foot);
  const airports = useMemo(() => foot.map((a): Airport => ({ ...a, drawing: skylineOf(a.icao).slice('sky-'.length) })), [key]);
  const { shown, phone } = useShown(airports, true), said = sentence && !form.greets && drawSentence(sentence, lost);
  // The way to fly there all the same stands with the sentence that names it, beside the large field there is no room on a tablet.
  const alone = way?.press === 'fly.ownRoute', on = way && <Button kind={dispatch ? 'link' : 'filled'} press={way.press} onPress={() => held.press(way.press)}>{way.text}</Button>;
  const lead: ReactNode = form.first
    ? <WhereTo key={fly.scenario} before={form.from ? `${form.from} to` : 'To'} hint="where?" label="Where to" wire="pre.to" press="fly.pick.where" onCode={held.where} onChange={held.unasked}
      ideas={ideas ? { label: ideas.label, codes: ideas.codes, wire: 'pre.ideas', name: (code) => [`Fly to ${code}`, ideas.towns[ideas.codes.indexOf(code)]].filter(Boolean).join(', ') } : undefined} />
    : <ValueGrid lead={<LeadValue word wire="pre.to" figure={`${form.from ?? ''} to ${form.to}`.trim()} />} />;
  return (
    <div className="wl-root" data-act={form.act ?? undefined}>
      <AppShell title="Fly" place={place} nav={nav} sky={heights ? <SkyOf heights={heights} /> : undefined} header={<Head told={told} lost={lost} chosen={head} net={net && <NetState {...net} />} />}
        stage={{
          before: true, values: <>{form.greets && sentence && <Greeting wire="pre.hello" second={sentence.second}>{sentence.text}</Greeting>}{lead}</>,
          sentence: said && (way?.press === 'plg.toPlugins' ? <div data-v="plg.need">{said}</div> : alone ? <div className="wl-page-before__ask">{said}{on}</div> : said),
          actions: ((dispatch || way) && !alone || form.more.length > 0) && <>
            {dispatch && <Button kind={dispatch.opens ? 'quiet' : 'filled'} icon="play" press={dispatch.opens ? 'fly.missing' : 'fly.dispatch'} busy={dispatch.busy} disabled={dispatch.disabled} onPress={held.dispatch}>Dispatch</Button>}
            {!alone && on}
            {form.more.map((l) => <Button key={l.press} kind="link" press={l.press} onPress={() => held.press(l.press)}>{l.text}</Button>)}
          </>,
          boxes: <>
            {form.boxes.map((box) => (box.id === 'way' ? <div className="wl-page-before__way" data-wide={form.boxes.length % 2 === 1} key={box.id}><Box box={box} held={held} /></div> : <Box key={box.id} box={box} held={held} />))}
            {nets && <div className="wl-page-before__net" data-v="pre.net"><span className="wl-page-before__label" aria-hidden="true">Network</span><Choice label="Network" press="fly.pick.net" options={nets.options as [Option, Option]} value={nets.value} disabled={nets.disabled} onPick={held.network} /></div>}
          </>,
          set: (
            <div className="wl-page-before__under">
              {held.looking && <Under line={{ key: 'sessions', text: 'Looking whether you are signed in', act: 'act.sessions', work: true, links: [] }} onPress={held.press} />}
              {set && <div className="wl-page-before__set"><SetBy by={set.by} facts={set.facts.map((f) => ({ ...f, wire: 'pre.set' }))} /></div>}
              {form.nothingSet && <p className="wl-page-before__line"><span className="wl-page-before__text">{form.nothingSet}</span></p>}
              {form.lines.map((one) => <Under key={one.key} line={one} onPress={held.press} />)}
            </div>
          ),
          line: drawing !== undefined && <Line model={picture.model} label={picture.label} list={picture.list} drawing={drawing} still={still} />,
          ...(shown.length > 0 && {
            foot: <Foot airports={shown} phone={phone} ground modes={MODES} wire="wx.brief" of={() => ({ mode: 'brief', onMode: () => {} })} />, pictures: <Pictures airports={shown} phone={phone} still={still} />,
          }),
          between: between && <div data-v="pre.mid"><Between {...between} /></div>,
        }} />
    </div>
  );
}

export default function Before(props: PageProps) {
  // The names in its sentences come with the catalogue, after the first picture.
  useTools();
  const held = useBefore(props);
  return held.today ? <HeldFly.Provider value={held.fly}>{props.today}</HeldFly.Provider> : <Form held={held} props={props} />;
}
