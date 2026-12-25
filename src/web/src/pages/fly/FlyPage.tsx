// The page of a flight. It draws what the stage model gives and knows nothing of the flight itself. A stage that is not built yet has the
// page of today in the new frame.
import { useEffect, useMemo } from 'react';
import { nowOf, remember, stageModel, type StageDrawing } from '../../stage/model.ts';
import { LeadValue } from '../../ui/base/LeadValue.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { ValueGrid } from '../../ui/base/ValueGrid.tsx';
import { Line } from '../../ui/line/Line.tsx';
import { WindArrows } from '../../ui/line/WindArrow.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { useTools } from '../../tools.ts';
import { useAircraftDrawing } from '../aircraftDrawing.ts';
import { Head } from '../Frame.tsx';
import type { PageProps } from '../registry.ts';
import { activities } from '../../wire/activities.ts';
import { useDispatch } from './Dispatch.tsx';
import { useMore, useNet, useOuts, useSaid, valueProps } from '../stageParts.tsx';

function Stage({ told, lost, place, actions, still, nav, front, drawing }: PageProps & { drawing: StageDrawing }) {
  const { values, picture, atc, calls, clear, ways } = drawing, now = nowOf(told), sentence = useSaid(drawing, lost, actions), plane = useAircraftDrawing(picture.model.aircraft.type);
  const all = useMemo(() => ({ ...drawing, values: atc ? [...values, atc.value] : values }), [drawing]), asks = useDispatch(drawing, { told, lost, place, actions, front }), more = useMore(all, clear && asks.press('quiet', clear), asks.underList), online = useNet(drawing, place, actions), { winds, nodes } = picture.model;
  const props = values.map((v) => ({ lead: v.lead, ...valueProps(v, now, lost, !sentence.refused), more: more.of(v) })), lead = props.find((p) => p.lead);
  return (
    <div className="wl-root" data-act={drawing.step?.act ?? undefined}>
      <AppShell title={drawing.list.title} place={place} nav={nav}
        header={<Head told={told} lost={lost} net={online.state} outs={useOuts(ways.outs, place, actions)} />}
        stage={{
          sentence: sentence.drawn,
          values: <ValueGrid lead={lead && <LeadValue {...lead} word={values.some((v) => v.lead && v.word)} />}>{props.filter((p) => !p.lead).map(({ lead: _, ...p }) => <Value key={p.wire} {...p} />)}</ValueGrid>,
          atc: atc && <Value {...valueProps(atc.value, now, lost, !sentence.refused)} call more={more.of(atc.value)} />,
          next: atc?.next && <Value wire="atc.next" next={atc.next} />,
          actions: asks.buttons.length > 0 && asks.buttons,
          // The type's own drawing is there in a moment; another one is never shown before it.
          line: plane !== undefined && <Line model={{ ...picture.model, nodes: nodes.map((n) => ({ ...n, press: more.stop(n.id) })) }} label={picture.label} list={picture.list} drawing={plane} still={still}
            // Rings leave the aircraft while a controller waits.
            activity={calls ? { kind: 'ask', work: true, from: picture.model.aircraft.at, to: picture.model.aircraft.at } : asks.activity} steps={asks.steps} route={drawing.route}>{(view) => <WindArrows winds={winds} view={view} move={!still} />}</Line>,
        }} />
      {more.drawn}
      {online.menu}
      {asks.panels}
    </div>
  );
}

export default function FlyPage(props: PageProps) {
  const { told, lost, last, front, today } = props;
  // The names in its sentences come with the catalogue, after the first picture.
  const names = useTools(), model = useMemo(() => stageModel(told, { lost, last: last.current, front: front.ask, later: front.later, acts: activities }), [told, lost, last, front.ask, front.later, names]);
  useEffect(() => { last.current = remember(told, model, last.current); }, [told, model, last]);
  return model.built ? <Stage {...props} drawing={model} /> : today;
}
