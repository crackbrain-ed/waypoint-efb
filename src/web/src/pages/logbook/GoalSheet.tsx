// The sheet that changes the goals. A goal stands only when the core has said so: until then the sheet stays open with what was chosen, and
// says why nothing was saved.
import { useMemo, useState, useSyncExternalStore, type RefObject } from 'react';
import { bandChoice, bandOf, bandOptions, choiceOf, draftOf, firstOptions, goalsOf, hasBand, NO_SECOND, nowSay, secondOptions, withFirst, words, type Draft } from '../../stage/insights/focus.ts';
import type { Coaching, GoalChoice, GoalId } from '../../state.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { SelectBox } from '../../ui/form/SelectBox.tsx';
import { Popover } from '../../ui/overlay/Popover.tsx';
import type { Outcome } from '../../wire/actions.ts';
import type { TabProps } from './tab.ts';

const LIST = { close: words.close, reading: words.reading, none: words.none, most: '', count: String };
/** Why nothing was saved. Null where something else says it, as the lock does. */
const whyNot = (out: Outcome<unknown>): string | null => (out.end === 'refused' ? out.says : out.end === 'lost' ? words.lost : out.end === 'dropped' ? words.other : null);

export function GoalSheet({ head, coaching, lost, actions, again, change, onClose }: Pick<TabProps, 'lost' | 'actions' | 'again' | 'change'> & { head: RefObject<HTMLDivElement | null>; coaching: Coaching; onClose: () => void }) {
  // The version of the goals the pilot has seen. One that arrives meanwhile must not make this draft current: only a refusal shows the newer goals.
  const [seen, see] = useState(coaching.version), [draft, setDraft] = useState<Draft>(() => draftOf(coaching)), [why, setWhy] = useState<string | null>(null), [stale, setStale] = useState<'asked' | 'shown' | null>(null);
  const running = useSyncExternalStore(actions.subscribe, actions.running).find((r) => r.id === 'ins.goals.save');
  // The place beside Change: the button itself keeps the focus.
  const anchor = useMemo(() => ({ get current() { return head.current?.querySelector('button') ?? null; } }), [head]);
  if (stale === 'asked' && seen !== coaching.version) { see(coaching.version); setStale('shown'); }
  const busy = !!running, sentPick = busy && !(running.args as { goals: GoalChoice[] }).goals.length;
  // Why nothing was saved stays until the next Save, with the newer goals: a change of the draft must not hide what Save would replace.
  const set = (part: Partial<Draft>) => setDraft((now) => ({ ...now, ...part }));
  // While the core is asked the sheet stays: its refusal would have no place.
  const close = () => { if (!busy || lost) onClose(); };

  const send = async (goals: GoalChoice[]) => {
    setWhy(null);
    setStale(null);
    const out = await actions.press('ins.goals.save', { goals, version: seen });
    if (out.end === 'done') {
      change({ coaching: out.answer });
      return onClose();
    }
    setWhy(whyNot(out));
    if (out.end === 'refused' && out.code === 'coaching-changed') { setStale('asked'); again(); }
  };
  const said = why ?? (lost ? words.lost : null);
  return (
    <Popover anchor={anchor} open onClose={close} title={words.title} heading close={words.close}>
      <div className="wl-page-insights-form__sheet" data-v="ins.focus.form">
        <SelectBox label={words.first} explain={words.firstExplain} placeholder={words.choose} value={choiceOf(draft.first)} options={firstOptions(coaching)} words={LIST} press="ins.goals.first" disabled={busy} onPick={(id) => set(withFirst(draft, id as GoalId))} />
        <SelectBox label={words.second} explain={words.secondExplain} placeholder={words.noSecond} value={draft.second ? choiceOf(draft.second) : { id: NO_SECOND, text: words.noSecond }} options={secondOptions(coaching, draft)} words={LIST} press="ins.goals.second" disabled={busy}
          onPick={(id) => set({ second: id === NO_SECOND ? null : id as GoalId })} />
        {hasBand(draft) && <SelectBox label={words.band} explain={words.bandExplain} placeholder={words.choose} value={bandChoice(draft.band)} options={bandOptions(coaching)} words={LIST} press="ins.goals.band" disabled={busy} onPick={(id) => set({ band: bandOf(coaching, id) ?? draft.band })} />}
        {said && <Sentence tone="failed" icon="failed" second={stale === 'shown' && why ? nowSay(coaching) : undefined}>{said}</Sentence>}
        <div className="wl-page-insights-form__presses">
          <Button press="ins.goals.save" busy={busy && !sentPick} disabled={busy || lost} onPress={() => void send(goalsOf(draft))}>{words.save}</Button>
          <Button kind="quiet" press="ins.goals.save" busy={sentPick} disabled={busy || lost} onPress={() => void send([])}>{words.pick}</Button>
          <Button kind="link" press="ins.goals.cancel" disabled={busy && !lost} onPress={close}>{words.cancel}</Button>
        </div>
      </div>
    </Popover>
  );
}
