// What every page of a stage draws the same way: a value of the model, a press of it, and its sentence. The pages take them from here.
import { useEffect, useRef, useState, useSyncExternalStore, type ReactNode } from 'react';
import type { StageButton } from '../stage/buttons.ts';
import type { StageDrawing } from '../stage/model.ts';
import { oldText } from '../stage/old.ts';
import type { StageValue } from '../stage/values.ts';
import { Button } from '../ui/base/Button.tsx';
import { MoreList } from '../ui/base/MoreList.tsx';
import { Sentence } from '../ui/base/Sentence.tsx';
import type { ValueProps } from '../ui/base/Value.tsx';
import { Popover } from '../ui/overlay/Popover.tsx';
import type { Actions } from '../wire/actions.ts';
import type { SentId } from '../wire/presses/index.ts';

/** A value of the model as the component takes it. An old one goes with its age, always: its own, or the one the sentence says for all. `said`: that sentence is drawn. */
export function valueProps(v: StageValue, now: string, lost: boolean, said = true): ValueProps {
  const { wire, label, tag, under, toDeg } = v, all = { wire, label, tag, under, toDeg };
  switch (v.state) {
    case 'sign': return { ...all, state: 'sign', sign: v.sign };
    case 'stale': return { ...all, figure: v.figure, unit: v.unit, old: said && v.said ? true : oldText(v.at, now, lost) };
    case 'ok': return { ...all, figure: v.figure, unit: v.unit };
  }
}

/**
 * The lists behind the values of a stage: what makes each value the button of its list, and the one that is open. It follows the readings,
 * and closes when its value is gone or the stage is another one.
 */
export function useMore(stage: string, values: readonly StageValue[]): { of: (v: StageValue) => ValueProps['more']; drawn: ReactNode } {
  const [asked, setAsked] = useState<{ stage: string; wire: string } | null>(null), opener = useRef<HTMLElement>(null);
  const shown = asked?.stage === stage ? values.find((v) => v.wire === asked.wire) : undefined, gone = asked !== null && !shown, close = () => setAsked(null);
  // Coming back later does not open it again.
  useEffect(() => { if (gone) close(); }, [gone]);
  return {
    of: (v) => ({ press: 'more.value', open: v === shown, onPress: (from) => { opener.current = from; setAsked({ stage, wire: v.wire }); } }),
    drawn: <Popover anchor={opener} open={shown !== undefined} onClose={close} title={shown?.more.title ?? ''} heading close="Close">{shown && <MoreList rows={shown.more.rows} />}</Popover>,
  };
}

/** A press of the model. While it is on its way to the core its button shows that. */
export function Press({ button, kind, actions }: { button: StageButton; kind: 'filled' | 'quiet' | 'link'; actions: Actions }) {
  const running = useSyncExternalStore(actions.subscribe, actions.running), id = button.press as SentId;
  // The model names a press of the maps with what it is sent with.
  const press = actions.press as (id: SentId, args: unknown) => Promise<unknown>;
  return <Button kind={kind} icon={button.icon ?? undefined} press={id} disabled={button.disabled} busy={running.some((r) => r.id === id)} onPress={() => void press(id, button.args)}>{button.label}</Button>;
}

/** The sentence, or null so that the page keeps no room for one. What the core did not do, and why, is more urgent than anything the stage says. */
export function useSaid({ sentence, buttons }: StageDrawing, lost: boolean, actions: Actions): { drawn: ReactNode; refused: boolean } {
  const ids = Object.values(buttons).flatMap((b) => (b ? [b.press as SentId] : []));
  const refused = useSyncExternalStore(actions.subscribe, () => ids.map(actions.refusal).find((r) => r !== null) ?? null);
  if (refused && !lost) return { refused: true, drawn: <Sentence tone="failed" icon="failed" second={refused.fix ?? undefined}>{refused.says}</Sentence> };
  return { refused: false, drawn: sentence && <Sentence tone={sentence.tone} icon={sentence.icon} second={sentence.second} tag={sentence.tag} work={!lost}>{sentence.text}</Sentence> };
}
