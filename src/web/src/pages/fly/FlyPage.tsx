// The page of a flight. It draws what the stage model gives and knows nothing of the flight itself. A stage that is not built yet has the
// page of today in the new frame.
import { useEffect, useMemo } from 'react';
import type { ScreenStage } from '../../flightScreen.ts';
import { nowOf, remember, stageModel, type StageDrawing } from '../../stage/model.ts';
import { LeadValue } from '../../ui/base/LeadValue.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { ValueGrid } from '../../ui/base/ValueGrid.tsx';
import { Line } from '../../ui/line/Line.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { NetState } from '../../ui/shell/NetState.tsx';
import { may } from '../../wire/place.ts';
import type { SentId } from '../../wire/presses/index.ts';
import { useTools } from '../../tools.ts';
import { useAircraftDrawing } from '../aircraftDrawing.ts';
import { Head } from '../Frame.tsx';
import type { PageProps } from '../registry.ts';
import { Press, useMore, useSaid, valueProps } from '../stageParts.tsx';
import { useAround } from './airports.tsx';

function Stage({ told, lost, place, actions, still, nav, drawing }: PageProps & { drawing: StageDrawing & { stage: ScreenStage } }) {
  const { values, buttons, picture, net } = drawing, now = nowOf(told), sentence = useSaid(drawing, lost, actions), plane = useAircraftDrawing(picture.model.aircraft.type);
  const more = useMore(drawing), around = useAround({ told, lost, still }, drawing), { nodes } = picture.model;
  const props = values.map((v) => ({ lead: v.lead, ...valueProps(v, now, lost, !sentence.refused), more: more.of(v) })), lead = props.find((p) => p.lead);
  const pressed = (['filled', 'quiet', 'link'] as const).flatMap((kind) => { const b = buttons[kind]; return b && may(b.press as SentId, place) ? [<Press key={kind} kind={kind} button={b} actions={actions} />] : []; });
  return (
    <div className="wl-root">
      <AppShell title={drawing.list.title} place={place} nav={nav} sky={around.sky}
        header={<Head told={told} lost={lost} net={<NetState state={net.state} text={net.text} short={net.short} old={net.stale} />} />}
        stage={{
          sentence: sentence.drawn,
          values: <ValueGrid lead={lead && <LeadValue {...lead} />}>{props.filter((p) => !p.lead).map(({ lead: _, ...p }) => <Value key={p.wire} {...p} />)}</ValueGrid>,
          actions: pressed.length > 0 && pressed,
          // The type's own drawing is there in a moment; another one is never shown before it.
          line: plane !== undefined && <Line model={{ ...picture.model, nodes: nodes.map((n) => ({ ...n, press: more.stop(n.id) })) }} label={picture.label} list={[...picture.list, ...around.said]} drawing={plane} still={still}>{around.under}</Line>,
          ...around.bands,
        }} />
      {more.drawn}{around.drawn}
    </div>
  );
}

export default function FlyPage(props: PageProps) {
  const { told, lost, last, today } = props;
  // The names in its sentences come with the catalogue, after the first picture.
  const names = useTools(), model = useMemo(() => stageModel(told, { lost, last: last.current }), [told, lost, last, names]);
  useEffect(() => { last.current = remember(told, model, last.current); }, [told, model, last]);
  return model.built ? <Stage {...props} drawing={model} /> : today;
}
