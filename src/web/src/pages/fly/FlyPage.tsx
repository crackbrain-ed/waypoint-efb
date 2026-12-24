// The page of a flight. It draws what the stage model gives and knows nothing of the flight itself. A stage that is not built yet has the
// page of today in the new frame.
import { useEffect, useMemo, useSyncExternalStore } from 'react';
import { nowOf, remember, stageModel, type StageDrawing } from '../../stage/model.ts';
import type { StageButton } from '../../stage/buttons.ts';
import { oldText } from '../../stage/old.ts';
import type { StageValue } from '../../stage/values.ts';
import { Button } from '../../ui/base/Button.tsx';
import { LeadValue } from '../../ui/base/LeadValue.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { Value, type ValueProps } from '../../ui/base/Value.tsx';
import { ValueGrid } from '../../ui/base/ValueGrid.tsx';
import { Line } from '../../ui/line/Line.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { NetState } from '../../ui/shell/NetState.tsx';
import type { Actions } from '../../wire/actions.ts';
import { may } from '../../wire/place.ts';
import type { SentId } from '../../wire/presses/index.ts';
import { useAircraftDrawing } from '../aircraftDrawing.ts';
import { Head } from '../Frame.tsx';
import type { PageProps } from '../registry.ts';

/** A value of the model as the component takes it. An old one goes with its age, always. */
export function valueProps(v: StageValue, now: string, lost: boolean): ValueProps {
  const { wire, label, tag, under, toDeg } = v, all = { wire, label, tag, under, toDeg };
  switch (v.state) {
    case 'sign': return { ...all, state: 'sign', sign: v.sign };
    case 'stale': return { ...all, figure: v.figure, unit: v.unit, old: oldText(v.at, now, lost) };
    case 'ok': return { ...all, figure: v.figure, unit: v.unit };
  }
}

/** A press of the model. While it is on its way to the core its button shows that. */
function Press({ button, kind, actions }: { button: StageButton; kind: 'filled' | 'quiet' | 'link'; actions: Actions }) {
  const running = useSyncExternalStore(actions.subscribe, actions.running), id = button.press as SentId;
  // The model names a press of the maps with what it is sent with.
  const press = actions.press as (id: SentId, args: unknown) => Promise<unknown>;
  return <Button kind={kind} icon={button.icon ?? undefined} press={id} disabled={button.disabled} busy={running.some((r) => r.id === id)} onPress={() => void press(id, button.args)}>{button.label}</Button>;
}

/** What the core did not do, and why: more urgent than anything the stage says. */
function Said({ sentence, buttons, lost, actions }: Pick<StageDrawing, 'sentence' | 'buttons'> & { lost: boolean; actions: Actions }) {
  const ids = Object.values(buttons).flatMap((b) => (b ? [b.press as SentId] : []));
  const refused = useSyncExternalStore(actions.subscribe, () => ids.map(actions.refusal).find((r) => r !== null) ?? null);
  if (refused && !lost) return <Sentence tone="failed" icon="failed" second={refused.fix ?? undefined}>{refused.says}</Sentence>;
  return sentence && <Sentence tone={sentence.tone} icon={sentence.icon} second={sentence.second} tag={sentence.tag} work={!lost}>{sentence.text}</Sentence>;
}

function Stage({ told, lost, place, actions, still, nav, drawing }: PageProps & { drawing: StageDrawing }) {
  const { sentence, values, buttons, picture, net } = drawing, now = nowOf(told), plane = useAircraftDrawing(picture.model.aircraft.type);
  const props = values.map((v) => ({ lead: v.lead, ...valueProps(v, now, lost) })), lead = props.find((p) => p.lead);
  const pressed = (['filled', 'quiet', 'link'] as const).flatMap((kind) => { const b = buttons[kind]; return b && may(b.press as SentId, place) ? [<Press key={kind} kind={kind} button={b} actions={actions} />] : []; });
  return (
    <div className="wl-root">
      <AppShell place={place} nav={nav}
        header={<Head told={told} lost={lost} net={<NetState state={net.state} text={net.text} short={net.short} />} />}
        stage={{
          sentence: <Said sentence={sentence} buttons={buttons} lost={lost} actions={actions} />,
          values: <ValueGrid lead={lead && <LeadValue {...lead} />}>{props.filter((p) => !p.lead).map(({ lead: _, ...p }) => <Value key={p.wire} {...p} />)}</ValueGrid>,
          actions: pressed.length > 0 && pressed,
          // The type's own drawing is there in a moment; another one is never shown before it.
          line: plane !== undefined && <Line model={picture.model} label={picture.label} list={picture.list} drawing={plane} still={still} />,
        }} />
    </div>
  );
}

export default function FlyPage(props: PageProps) {
  const { told, lost, last, today } = props;
  const model = useMemo(() => stageModel(told, { lost, last: last.current }), [told, lost, last]);
  useEffect(() => { last.current = remember(told, model, last.current); }, [told, model, last]);
  return model.built ? <Stage {...props} drawing={model} /> : today;
}
