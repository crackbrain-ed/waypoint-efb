// The page before a flight: where to, the boxes of the form with their lists, and Dispatch. It draws what stage/form.ts gives. A case that is
// not built here yet has the page of today.
import { useMemo, type ReactNode } from 'react';
import { useAirport } from '../../airports.ts';
import type { FormBox, FormLine } from '../../stage/form.ts';
import { footBefore, headBefore, lineBefore, momentOf, netBefore, wayBefore } from '../../stage/formLine.ts';
import { endsOf } from '../../stage/light.ts';
import { pictureOf } from '../../stage/picture.ts';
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

const WORDS = { close: 'Close', reading: 'Reading the list', none: 'Nothing fits.', most: 'Type to find more.', count: (rows: number) => (rows === 1 ? '1 row' : `${rows} rows`) };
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
  <div className="wl-page-before__line" data-tone={tone}>
    {work && <WorkingRing icon="search" work />}{tone && <Icon name="needs-you" size={18} />}
    {text && <span role={work ? 'status' : undefined} data-v={wire} data-act={act}>{text}</span>}
    {links.map((l) => <Button key={l.press} kind="link" press={l.press} onPress={() => onPress(l.press)}>{l.text}</Button>)}
  </div>
);

function Form({ held, props: { told, lost, place, nav, still } }: { held: Held; props: PageProps }) {
  const { form, fly, names } = held, { sentence, dispatch, way, nets, set, ideas } = form, planned = fly.kind !== 'free';
  const type = fly.airline ? fly.fleetEntry?.typeName ?? null : fly.type || null;
  const line = lineBefore({ s: told, kind: fly.kind, online: fly.online, scenario: fly.scenario, type, hhmm: fly.hhmm, planMade: !!fly.plan, apps: held.apps }), head = headBefore(form, { callsign: planned && form.to ? fly.callsign : '', airline: fly.airline ? fly.identity?.name ?? null : null, type });
  const drawing = useAircraftDrawing(type), picture = pictureOf(line, { callsign: null, meta: '', clock: '', more: { title: '', rows: [] }, from: form.from, to: form.to, free: null }, null);
  const from = useAirport(form.from), to = useAirport(form.to), ends = endsOf(told, from, to), { between, heights } = wayBefore(told, ends, form.minutes, fly.airline && fly.row ? fly.departureAt : momentOf(told, fly.hhmm));
  const towns = [form.from, form.to].map((code) => code && names(code).town).join();
  const airports = useMemo(() => footBefore({ from: form.from, to: form.to }, (code) => names(code).town, planned).map((a): Airport => ({ ...a, drawing: skylineOf(a.icao).slice('sky-'.length) })), [form.from, form.to, towns, planned]);
  const { shown, phone } = useShown(airports, true), net = netBefore(nets), said = sentence && !form.greets && drawSentence(sentence, lost);
  const lead: ReactNode = form.first
    ? <WhereTo key={fly.scenario} before={form.from ? `${form.from} to` : 'To'} hint="where?" label="Where to" wire="pre.to" press="fly.pick.where" onCode={held.where} onChange={held.unasked}
      ideas={ideas ? { label: ideas.label, codes: ideas.codes, wire: 'pre.ideas', name: (code) => [`Fly to ${code}`, names(code).town].filter(Boolean).join(', ') } : undefined} />
    : <ValueGrid lead={<LeadValue word wire="pre.to" figure={`${form.from ?? ''} to ${form.to}`.trim()} />} />;
  return (
    <div className="wl-root" data-act={form.act ?? undefined}>
      <AppShell title="Fly" place={place} nav={nav} sky={heights ? <SkyOf heights={heights} /> : undefined} header={<Head told={told} lost={lost} chosen={head} net={net && <NetState {...net} />} />}
        stage={{
          before: true, values: <>{form.greets && sentence && <Greeting wire="pre.hello" second={sentence.second}>{sentence.text}</Greeting>}{lead}</>,
          sentence: said && (way?.press === 'plg.toPlugins' ? <div data-v="plg.need">{said}</div> : said),
          actions: (dispatch || way) && <>
            {dispatch && <Button kind={dispatch.opens ? 'quiet' : 'filled'} icon="play" press={dispatch.opens ? 'fly.missing' : 'fly.dispatch'} busy={dispatch.busy} disabled={dispatch.disabled} onPress={held.dispatch}>Dispatch</Button>}
            {way && <Button kind={dispatch ? 'link' : 'filled'} press={way.press} onPress={() => held.press(way.press)}>{way.text}</Button>}
          </>,
          boxes: <>
            {form.boxes.map((box) => <Box key={box.id} box={box} held={held} />)}
            {nets && <div className="wl-page-before__net" data-v="pre.net"><span className="wl-page-before__label" aria-hidden="true">Network</span><Choice label="Network" press="fly.pick.net" options={nets.options as [Option, Option]} value={nets.value} disabled={nets.disabled} onPick={held.network} /></div>}
          </>,
          set: (
            <div className="wl-page-before__under">
              {held.looking && <Under line={{ key: 'sessions', text: 'Looking whether you are signed in', act: 'act.sessions', work: true, links: [] }} onPress={held.press} />}
              {set && <SetBy by={set.by} facts={set.facts.map((f) => ({ ...f, wire: 'pre.set' }))} />}
              {form.nothingSet && <p className="wl-page-before__line">{form.nothingSet}</p>}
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
  return held.today ? props.today : <Form held={held} props={props} />;
}
