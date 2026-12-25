// What every page of a stage draws the same way: a value of the model, a press of it, and its sentence. The pages take them from here.
import { useEffect, useRef, useState, useSyncExternalStore, type ReactNode } from 'react';
import type { StageButton } from '../stage/buttons.ts';
import type { StageDrawing } from '../stage/model.ts';
import { oldText } from '../stage/old.ts';
import type { StageList } from '../stage/more.ts';
import type { StageValue } from '../stage/values.ts';
import { Button } from '../ui/base/Button.tsx';
import { MoreList } from '../ui/base/MoreList.tsx';
import { Sentence } from '../ui/base/Sentence.tsx';
import type { ValueProps } from '../ui/base/Value.tsx';
import type { LineStop } from '../ui/line/geometry.ts';
import { Popover } from '../ui/overlay/Popover.tsx';
import type { Actions } from '../wire/actions.ts';
import type { SentId } from '../wire/presses/index.ts';

/** A value of the model as the component takes it. An old one goes with its age, always: its own, or the one the sentence says for all. `said`: that sentence is drawn. */
export function valueProps(v: StageValue, now: string, lost: boolean, said = true): ValueProps {
  const { wire, label, icon, tag, under, toDeg } = v, all = { wire, label, icon, tag, under, toDeg };
  switch (v.state) {
    case 'sign': return { ...all, state: 'sign', sign: v.sign };
    case 'stale': return { ...all, figure: v.figure, unit: v.unit, old: said && v.said ? true : oldText(v.at, now, lost) };
    case 'ok': return { ...all, figure: v.figure, unit: v.unit };
  }
}

/**
 * The lists of a stage, behind its values and the stops of its line: what makes each of them the button of its list, and the one that is open.
 * It follows the readings, and closes when what it belongs to is gone or the stage is another one.
 */
export function useMore({ list: { title: stage }, values, stops }: Pick<StageDrawing, 'list' | 'values' | 'stops'>): { of: (v: StageValue) => ValueProps['more']; stop: (id: string) => LineStop['press']; drawn: ReactNode } {
  type Asked = { stage: string; kind: 'value' | 'stop'; id: string };
  const [asked, setAsked] = useState<Asked | null>(null), opener = useRef<HTMLElement>(null);
  const shown: StageList | undefined = asked?.stage !== stage ? undefined : asked.kind === 'stop' ? stops[asked.id] : values.find((v) => v.wire === asked.id)?.more, gone = asked !== null && !shown, close = () => setAsked(null);
  const open = (kind: Asked['kind'], id: string) => (from: HTMLElement) => { opener.current = from; setAsked({ stage, kind, id }); }, isOpen = (kind: Asked['kind'], id: string) => !!shown && asked!.kind === kind && asked!.id === id;
  // Coming back later does not open it again.
  useEffect(() => { if (gone) close(); }, [gone]);
  return {
    // One with nothing behind it is no button.
    of: (v) => (v.more.rows.length ? { press: 'more.value', open: isOpen('value', v.wire), onPress: open('value', v.wire) } : undefined),
    stop: (id) => (stops[id] ? { id: 'more.stop', open: isOpen('stop', id), run: open('stop', id) } : undefined),
    drawn: <Popover anchor={opener} open={shown !== undefined} onClose={close} title={shown?.title ?? ''} heading close="Close">{shown && <MoreList rows={shown.rows} />}</Popover>,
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
  return { refused: false, drawn: sentence && <Sentence tone={sentence.tone} icon={sentence.icon} second={sentence.second} tag={sentence.tag} share={sentence.share} work={!lost}>{sentence.text}</Sentence> };
}
