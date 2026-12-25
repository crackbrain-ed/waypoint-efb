// The page of a flight. It draws what the stage model gives and knows nothing of the flight itself. A stage that is not built yet has the
// page of today in the new frame.
import { useContext, useEffect, useMemo } from 'react';
import { DebriefContext } from '../../debriefPage.ts';
import type { ScreenStage } from '../../flightScreen.ts';
import { ownEnded } from '../../stage/debrief/flight.ts';
import { nowOf, remember, stageModel, type StageDrawing } from '../../stage/model.ts';
import { LeadValue } from '../../ui/base/LeadValue.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { ValueGrid } from '../../ui/base/ValueGrid.tsx';
import { Line } from '../../ui/line/Line.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { may } from '../../wire/place.ts';
import type { SentId } from '../../wire/presses/index.ts';
import { useTools } from '../../tools.ts';
import { useAircraftDrawing } from '../aircraftDrawing.ts';
import { Debrief } from '../debrief/Debrief.tsx';
import { Head } from '../Frame.tsx';
import type { PageProps } from '../registry.ts';
import { Press, useMore, useNet, useOuts, useSaid, valueProps } from '../stageParts.tsx';
import { useAround } from './airports.tsx';

function Stage({ told, lost, place, actions, still, nav, drawing }: PageProps & { drawing: StageDrawing & { stage: ScreenStage } }) {
  const { values, buttons, picture, atc, calls, clear, ways } = drawing, now = nowOf(told), sentence = useSaid(drawing, lost, actions), plane = useAircraftDrawing(picture.model.aircraft.type);
  const all = useMemo(() => ({ ...drawing, values: atc ? [...values, atc.value] : values }), [drawing]), more = useMore(all, clear && <Press kind="quiet" button={clear} actions={actions} />), online = useNet(drawing, place, actions), around = useAround({ told, lost, still }, drawing), { nodes } = picture.model;
  const props = values.map((v) => ({ lead: v.lead, ...valueProps(v, now, lost, !sentence.refused), more: more.of(v) })), lead = props.find((p) => p.lead);
  const pressed = (['filled', 'quiet', 'link'] as const).flatMap((kind) => { const b = buttons[kind]; return b && may(b.press as SentId, place) ? [<Press key={kind} kind={kind} button={b} actions={actions} />] : []; });
  return (
    <div className="wl-root">
      <AppShell title={drawing.list.title} place={place} nav={nav} sky={around.sky}
        header={<Head told={told} lost={lost} net={online.state} outs={useOuts(ways.outs, place, actions)} />}
        stage={{
          sentence: sentence.drawn,
          values: <ValueGrid lead={lead && <LeadValue {...lead} />}>{props.filter((p) => !p.lead).map(({ lead: _, ...p }) => <Value key={p.wire} {...p} />)}</ValueGrid>,
          atc: atc && <Value {...valueProps(atc.value, now, lost, !sentence.refused)} call more={more.of(atc.value)} />,
          next: atc?.next && <Value wire="atc.next" next={atc.next} />,
          actions: pressed.length > 0 && pressed,
          // The type's own drawing is there in a moment; another one is never shown before it.
          line: plane !== undefined && <Line model={{ ...picture.model, nodes: nodes.map((n) => ({ ...n, press: more.stop(n.id) })) }} label={picture.label} list={[...picture.list, ...around.said]} drawing={plane} still={still}
            // Rings leave the aircraft while a controller waits.
            activity={calls ? { kind: 'ask', work: true, from: picture.model.aircraft.at, to: picture.model.aircraft.at } : null}>{around.under}</Line>,
          ...around.bands,
        }} />
      {more.drawn}{around.drawn}
      {online.menu}
    </div>
  );
}

export default function FlyPage(props: PageProps) {
  const { told, lost, last, today } = props;
  // The names in its sentences come with the catalogue, after the first picture.
  const names = useTools(), model = useMemo(() => stageModel(told, { lost, last: last.current }), [told, lost, last, names]);
  useEffect(() => { last.current = remember(told, model, last.current); }, [told, model, last]);
  // The flight that has just ended: its debrief stands on the same line.
  const opened = useContext(DebriefContext), ended = ownEnded(told);
  if (opened && ended) return <Debrief {...props} from={opened} flight={ended} own key={ended} />;
  return model.built ? <Stage {...props} drawing={model} /> : today;
}
