// What every page of a stage draws the same way: a value of the model, a press of it, and its sentence. The pages take them from here.
import { useEffect, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore, type ReactNode } from 'react';
import type { StageButton } from '../stage/buttons.ts';
import type { StageDrawing } from '../stage/model.ts';
import { oldText } from '../stage/old.ts';
import type { StageList } from '../stage/more.ts';
import { inParts } from '../stage/planPart.ts';
import type { StageSentence } from '../stage/sentence.ts';
import type { StageValue } from '../stage/values.ts';
import type { StageWay, StageWays } from '../stage/ways.ts';
import { Button } from '../ui/base/Button.tsx';
import { MoreList, type MoreRow } from '../ui/base/MoreList.tsx';
import { Sentence, type SentenceProps } from '../ui/base/Sentence.tsx';
import { StepNote, type StepNoteProps } from '../ui/base/StepNote.tsx';
import type { ValueProps } from '../ui/base/Value.tsx';
import type { LineStop } from '../ui/line/geometry.ts';
import { Menu, type MenuItem } from '../ui/overlay/Menu.tsx';
import { useOutsInMenu } from '../ui/lib/phone.ts';
import { Popover } from '../ui/overlay/Popover.tsx';
import type { Out } from '../ui/shell/Header.tsx';
import { NetState } from '../ui/shell/NetState.tsx';
import { useWait } from '../wait.ts';
import type { Actions } from '../wire/actions.ts';
import { may, type Place } from '../wire/place.ts';
import type { SentId } from '../wire/presses/index.ts';

/** A value of the model as the component takes it. An old one goes with its age, always: its own, or the one the sentence says for all. `said`: that sentence is drawn. */
export function valueProps(v: StageValue, now: string, lost: boolean, said = true): ValueProps {
  const { wire, icon, tag, under, toDeg } = v, label = v.word ? undefined : v.label, all = { wire, label, icon, tag, under, toDeg };
  switch (v.state) {
    case 'sign': return { ...all, state: 'sign', sign: v.sign };
    case 'stale': return { ...all, figure: v.figure, unit: v.unit, old: said && v.said ? true : oldText(v.at, now, lost) };
    case 'ok': return { ...all, figure: v.figure, unit: v.unit, was: v.was };
  }
}

/** The way from the list of a stop to that of one so close beside it that a finger can't tell them apart. */
const besideRow = (label: string, run: () => void): MoreRow => ({ label, text: 'close beside it', press: { id: 'more.beside', onward: true, run } });

/**
 * The lists of a stage, behind its values and the stops of its line: what makes each of them the button of its list, and the one that is open.
 * It follows the readings, and closes when what it belongs to is gone or the stage is another one. `clear`: what stands under the list of the
 * large value, where the messages are. The list of a stop that others lie close to ends with a press for each of them.
 */
export function useMore({ list: { title: stage }, values, stops, planSource }: Pick<StageDrawing, 'list' | 'values' | 'stops' | 'planSource'>, clear?: ReactNode, under?: (list: StageList) => ReactNode): { of: (v: StageValue) => ValueProps['more']; stop: (id: string) => LineStop['press']; shown: StageList | null; /** The stop whose list is open. */ at: string | null; drawn: ReactNode } {
  type Asked = { stage: string; kind: 'value' | 'stop'; id: string; crowd?: readonly string[] };
  const [asked, setAsked] = useState<Asked | null>(null), opener = useRef<HTMLElement>(null);
  const shown: StageList | undefined = asked?.stage !== stage ? undefined : asked.kind === 'stop' ? stops[asked.id] : values.find((v) => v.wire === asked.id && v.more.rows.length > 0)?.more, gone = asked !== null && !shown, close = () => setAsked(null);
  const open = (kind: Asked['kind'], id: string) => (from: HTMLElement, crowd?: readonly string[]) => { opener.current = from; setAsked({ stage, kind, id, crowd }); }, isOpen = (kind: Asked['kind'], id: string) => !!shown && asked!.kind === kind && asked!.id === id;
  // Coming back later does not open it again.
  useEffect(() => { if (gone) close(); }, [gone]);
  const beside = (asked?.crowd ?? []).filter((id) => id !== asked!.id && stops[id]).map((id) => besideRow(stops[id].title, () => setAsked({ ...asked!, id })));
  return {
    // One with nothing behind it is no button.
    of: (v) => (v.more.rows.length ? { press: 'more.value', open: isOpen('value', v.wire), onPress: open('value', v.wire) } : undefined),
    stop: (id) => (stops[id] ? { id: 'more.stop', open: isOpen('stop', id), run: open('stop', id) } : undefined),
    shown: shown ?? null, at: shown && asked!.kind === 'stop' ? asked!.id : null,
    // The large value's has the messages' press too, before what else can be done there.
    drawn: <Popover key={asked?.id} anchor={opener} open={shown !== undefined} onClose={close} title={shown?.title ?? ''} heading close="Close">{shown && <MoreList rows={inParts(shown.rows, planSource, beside)} actions={asked!.kind === 'value' && values.find((v) => v.lead)?.wire === asked!.id && clear ? <>{clear}{under?.(shown)}</> : under?.(shown)} />}</Popover>,
  };
}

/** A press of the model. While it is on its way to the core its button shows that. */
export function Press({ button, kind, actions }: { button: StageButton; kind: 'filled' | 'quiet' | 'link'; actions: Actions }) {
  const running = useSyncExternalStore(actions.subscribe, actions.running), id = button.press as SentId;
  // The model names a press of the maps with what it is sent with.
  const press = actions.press as (id: SentId, args: unknown) => Promise<unknown>;
  return <Button kind={kind} icon={button.icon ?? undefined} press={id} name={button.name} disabled={button.disabled} busy={running.some((r) => r.id === id)} onPress={() => void press(id, button.args)}>{button.label}</Button>;
}

/** The ways that may be used here: a link that the device's own browser follows, and in the tablet, which follows none, the press for it. */
function useWays<W extends StageWay>(all: W[], place: Place, actions: Actions) {
  const press = actions.press as (id: SentId, args: unknown) => Promise<unknown>;
  return all.filter((w) => may(w.press as SentId, place)).map((w) => ({ way: w, goes: w.href && !__TABLET__ ? { href: w.href } : { onPress: () => void press(w.press as SentId, w.args) } }));
}
/** Those in the head, while it is wide enough to draw them. */
export const useOuts = (outs: StageWays['outs'], place: Place, actions: Actions): Out[] => useWays(outs, place, actions).map(({ way, goes }) => ({ text: way.text, press: way.press, outside: way.opens, ...goes }));

/** The online state beside the callsign, and the menu it opens. With nothing to press it is only told. */
export function useNet({ net, ways: { outs, menu } }: Pick<StageDrawing, 'net' | 'ways'>, place: Place, actions: Actions): { state: ReactNode; menu: ReactNode } {
  const [open, setOpen] = useState(false), opener = useRef<HTMLElement>(null), plain = useRef<HTMLSpanElement>(null), close = () => setOpen(false), narrow = useOutsInMenu();
  const items = useWays<StageWay>(narrow ? [...outs, ...menu] : menu, place, actions).map(({ way, goes }): MenuItem => ({ icon: way.icon, text: way.text, press: way.press, ...(way.opens && { outside: way.opens }), ...goes })), there = items.length > 0;
  // The menu that goes with its last entry had the focus, and its opener is no button any more.
  useLayoutEffect(() => { if (open && !there && document.activeElement === document.body) plain.current?.focus({ preventScroll: true }); }, [there]);
  useEffect(() => { if (!there) close(); }, [there]);
  return {
    state: <NetState plain={plain} state={net.state} text={net.text} short={net.short} old={net.stale} work={!net.stale} {...(there && { open, press: 'net.menu', onPress: (from) => { opener.current = from; setOpen(true); } })} />,
    menu: <Popover anchor={opener} open={open && there} onClose={close} title={net.text} close="Close" narrow list><Menu label={net.text} items={items} onClose={close} /></Popover>,
  };
}

/** What the core says to a press that came too early, for as long as it holds. */
export function useEarly(actions: Actions, id: SentId): string | null {
  const refused = useSyncExternalStore(actions.subscribe, () => actions.refusal(id));
  return useWait(useMemo(() => (refused?.code === 'too-early' ? { words: refused.says, until: Date.now() + refused.waitSeconds * 1000 } : null), [refused]));
}

/** Their controls are in a menu or a list that has closed by then, or are gone with the state that had them. */
const OF_THE_HEAD: readonly SentId[] = ['net.track', 'out.charts', 'atc.clear', 'dis.read', 'emg.turn', 'going.yes', 'going.no', 'going.other', 'hung.wait', 'hung.crashed'];
/** A sentence of the model as it is drawn. */
export const sentenceProps = ({ text, second, ends, ...s }: StageSentence, lost: boolean, little = false): SentenceProps => ({ ...s, second: little && ends ? undefined : second, work: !lost, children: text });
export const drawSentence = (said: StageSentence, lost: boolean, little = false): ReactNode => <Sentence {...sentenceProps(said, lost, little)} />;
/** The sentence, or null so that the page keeps no room for one. What the core did not do, and why, is more urgent than anything the stage says. `listed`: the list that is open. `note`: the presses that stand with it. */
export function useSaid({ sentence, buttons, step, going }: Pick<StageDrawing, 'sentence' | 'buttons' | 'step' | 'going'>, lost: boolean, actions: Actions, little = false, listed: StageList | null = null, note: Pick<StepNoteProps, 'filled' | 'quiet' | 'answers' | 'outs'> = {}): { drawn: ReactNode; refused: boolean } {
  const ids = [...new Set([...Object.values(buttons).flatMap((b) => (b ? [b.press as SentId] : [])), ...[step, ...(step?.questions ?? [])].flatMap((q) => [...(q?.answers ?? []), ...(q?.ways ?? [])]).map((w) => w.press as SentId), ...(step?.questions ?? []).flatMap((q) => [q.filled, q.quiet]).flatMap((b) => (b ? [b.press as SentId] : [])), ...OF_THE_HEAD])];
  // One that came too early is over by itself. While the open list has its press, the words stand there.
  const held = useEarly(actions, 'dis.read'), there = !!listed?.presses?.some((p) => p.press === 'dis.read');
  const refused = useSyncExternalStore(actions.subscribe, () => ids.filter((id) => id !== 'dis.read' || (held !== null && !there) || actions.refusal(id)?.code !== 'too-early').map(actions.refusal).find((r) => r !== null) ?? null);
  // Questions that stand together are drawn with their presses, so here is only what is said over them.
  const own = sentence && !step?.questions ? <StepNote {...sentenceProps(sentence, lost, little)} {...note} part="words" /> : null;
  // The presses of a step stay, and so do the words they answer.
  if (refused && !lost) return { refused: true, drawn: <><Sentence tone="failed" icon="failed" second={refused.fix ?? undefined}>{refused.says}</Sentence>{(step || going || note.outs?.on?.length || note.outs?.stop?.length) && own}</> };
  return { refused: false, drawn: own };
}
