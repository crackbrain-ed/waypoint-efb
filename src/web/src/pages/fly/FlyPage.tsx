// The page of a flight. It draws what the stage model gives and knows nothing of the flight itself.
import { useContext, useEffect, useMemo, useRef } from 'react';
import { DebriefContext } from '../../debriefPage.ts';
import { isFlying, simAsk, type ScreenStage } from '../../flightScreen.ts';
import { ownEnded } from '../../stage/debrief/flight.ts';
import { NOTHING_SEEN, saidBy, seenNow } from '../../seen.ts';
import { flown } from '../../stage/going.ts';
import { momentOf, nowOf, remember, stageModel, type StageDrawing } from '../../stage/model.ts';
import { inEmergency } from '../../stage/emergency.ts';
import { headOf } from '../../stage/head.ts';
import { withWas } from '../../stage/was.ts';
import { LeadValue } from '../../ui/base/LeadValue.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { ValueGrid } from '../../ui/base/ValueGrid.tsx';
import { Line } from '../../ui/line/Line.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { useTools } from '../../tools.ts';
import { ToastContext } from '../../useToast.ts';
import { useLineDrawing } from '../aircraftDrawing.ts';
import { Debrief } from '../debrief/Debrief.tsx';
import { Head } from '../Frame.tsx';
import type { PageProps } from '../registry.ts';
import { activities } from '../../wire/activities.ts';
import { useMore, useNet, useOuts, useSaid, valueProps } from '../stageParts.tsx';
import { usePhone } from '../../ui/lib/phone.ts';
import { useAround } from './airports.tsx';
import { useDispatch } from './Dispatch.tsx';
import { Answered } from './Going.tsx';
import { useCameBack } from './useCameBack.ts';
import { useFootEvents } from './footEvents.tsx';
import { signWords } from './steps.ts';
import { useLook } from './useLook.tsx';
import { useWas } from './useWas.ts';

function Stage({ told, lost, place, actions, still, nav, front, onEnding, drawing: plain }: PageProps & { drawing: StageDrawing & { stage: ScreenStage } }) {
  useCameBack(told, place, actions);
  const was = useWas(told), drawing = useMemo(() => withWas(plain, was), [plain, was]);
  const { values, picture, atc, calls, clear, ways } = drawing, now = nowOf(told), phone = usePhone(), plane = useLineDrawing(picture.model.aircraft.type), asks = useDispatch(drawing, { told, lost, place, actions, front, onEnding });
  const all = useMemo(() => ({ ...drawing, values: atc ? [...values, atc.value] : values }), [drawing]), more = useMore(all, clear && asks.press('quiet', clear), asks.underList), online = useNet(drawing, place, actions), events = useFootEvents(told, lost, drawing.stage, actions, phone && asks.waits), around = useAround({ told, lost, still, actions }, drawing, events.foot, was, (asks.questions?.length ?? 0) > 2), { nodes } = picture.model, moment = drawing.bare ? null : momentOf(told, drawing.stage, picture.model);
  const flying = isFlying(drawing.stage) && !drawing.step && !drawing.bare, look = useLook(told, drawing, { flying, reads: more.at !== null });
  const sentence = useSaid(drawing, lost, actions, phone && !!atc, more.shown, asks.note);
  const props = values.map((v) => ({ lead: v.lead, ...valueProps(v, now, lost, !sentence.refused), more: more.of(v) })), lead = props.find((p) => p.lead);
  return (
    <div className="wl-root" data-act={drawing.step?.act ?? undefined}>
      <AppShell title={drawing.list.title} place={place} nav={nav} sky={around.sky}
        header={<Head told={told} lost={lost} chosen={{ meta: headOf(told, values.some((v) => v.wire === 'dis.type')).meta }} net={online.state} outs={useOuts(ways.outs, place, actions)} />}
        stage={{
          sentence: drawing.going ? <Answered key={drawing.going.key} going={drawing.going} lost={lost} phone={phone} refused={sentence.refused} actions={actions}>{sentence.drawn}</Answered> : sentence.drawn, answers: !!drawing.going, asks: asks.questions,
          values: <ValueGrid lead={lead && <LeadValue {...lead} word={values.some((v) => v.lead && v.word)} />}>{props.filter((p) => !p.lead).map(({ lead: _, ...p }) => <Value key={p.wire} {...p} />)}</ValueGrid>,
          atc: atc && <Value {...valueProps(atc.value, now, lost, !sentence.refused)} call whole={!asks.tight} more={more.of(atc.value)} />,
          next: atc?.next && <Value wire="atc.next" whole={!asks.tight} next={atc.next} />,
          actions: asks.buttons.length > 0 && asks.buttons,
          moment, flying, network: drawing.net.state !== 'offline' && !(phone && calls),
          // The type's own drawing is there in a moment; another one is never shown before it.
          line: plane !== undefined && <Line model={{ ...picture.model, nodes: nodes.map((n) => ({ ...n, press: more.stop(n.id) })) }} label={picture.label} list={[...picture.list, ...around.said]} drawing={plane} still={still} moment={moment} look={look.camera} views={look.views}
            // Rings leave the aircraft while a controller waits.
            activity={calls ? { kind: 'ask', work: true, from: picture.model.aircraft.at, to: picture.model.aircraft.at } : asks.activity} steps={asks.steps} apps={drawing.apps && { id: 'start', apps: drawing.apps, states: signWords }} route={drawing.route}>{around.under}</Line>,
          ...around.bands,
          notes: drawing.bare ? [] : events.notes, tight: asks.tight, ...(asks.full && { pictures: undefined }),
        }} />
      {more.drawn}{around.drawn}
      {online.menu}
      {asks.panels}
    </div>
  );
}

export default function FlyPage(given: PageProps) {
  // Elsewhere than booked every part of the page has the new airport as its arrival.
  const props = { ...given, told: flown(given.told) };
  const { told, lost, last, front, instead } = props;
  // The names in its sentences come with the catalogue, after the first picture.
  const names = useTools(), model = useMemo(() => stageModel(told, { lost, last: last.current, front: front.ask, later: front.later, everything: front.everything, near: front.near, acts: activities }), [told, lost, last, front.ask, front.later, front.everything, front.near, names]);
  useEffect(() => { last.current = remember(told, model, last.current); }, [told, model, last]);
  // What wayPoint saw for itself, in a short message.
  const tell = useContext(ToastContext), seen = useRef(NOTHING_SEEN), asks = simAsk(told)?.flightId, sim = !!asks && asks !== front.later;
  useEffect(() => {
    const now = seenNow(seen.current, told, sim);
    seen.current = now.seen;
    if (now.tell && !inEmergency(told) && !saidBy(now.tell, model.built ? model.sentence?.text : undefined)) tell(now.tell);
  }, [told, sim]);
  // The flight that has just ended: its debrief stands on the same line.
  const opened = useContext(DebriefContext), ended = ownEnded(told);
  if (opened && ended) return <Debrief {...props} from={opened} flight={ended} own key={ended} />;
  return model.built ? <Stage {...props} drawing={model} /> : instead;
}
