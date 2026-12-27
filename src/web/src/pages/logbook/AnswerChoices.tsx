// What is chosen on the page of a question: the type and how many flights over it, and what they are split by under it.
import { useLayoutEffect, useRef } from 'react';
import { words as answers } from '../../stage/insights/answers.ts';
import { askOf, isOfType, ofSay, rangeIn, rangesOf, splitsOf, standsSay, typeSay, typesOf, words } from '../../stage/insights/choice.ts';
import { list, SEARCH_FROM } from '../../stage/insights/set.ts';
import { MOST, splitDrawn, stillSplit, words as split, type SplitQuestion } from '../../stage/insights/split.ts';
import type { Question } from '../../book.ts';
import type { Asked, Insights } from '../../state.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { GroupRows } from '../../ui/data/GroupRows.tsx';
import { Choice, type ChoiceProps } from '../../ui/form/Choice.tsx';
import { SelectBox } from '../../ui/form/SelectBox.tsx';
import type { TabProps } from './tab.ts';
import { useKept } from './useKept.ts';
import { Ways } from './Ways.tsx';

export type Now = 'told' | 'reading' | 'unread';
export type Pick = (choice: { type?: string; range?: string; split?: string }) => void;

/** `chosen` is what the address has, `type` and `asked` what stands on the page. */
export function TypePick({ view, chosen, label, onPick, press }: { view: Insights; chosen: string | null; label: string; onPick: (type: string) => void; press: string }) {
  const types = typesOf(view);
  return <SelectBox label={label} placeholder={words.pick} value={types.find((t) => t.id === chosen)} options={types} words={list} search={types.length > SEARCH_FROM ? { hint: words.type } : undefined} press={press} onPick={onPick} />;
}

export function Failed({ failed, lost, again, quiet }: { failed: string; lost: boolean; again: () => void; quiet: boolean }) {
  return (
    <div className="wl-page-logbook__group">
      <Sentence tone="failed" icon="failed" second={failed}>{answers.unread}</Sentence>
      <div><Button kind={quiet ? 'quiet' : 'filled'} press="ins.answer.again" disabled={lost} onPress={again}>{answers.again}</Button></div>
    </div>
  );
}

export function Choices({ id, view, sub, type, asked, now, onPick }: { id: Question; type: string | null; asked: Asked | null; now: Now; onPick: Pick } & globalThis.Pick<TabProps, 'view' | 'sub'>) {
  const ranges = asked ? rangesOf(asked) : [], chosen = sub.type ?? view.answers.type, typed = isOfType(id) && typesOf(view).length > 0;
  if (!typed && !asked?.range) return null;
  const of = asked?.range ? ofSay(asked, view) : type === null ? null : typeSay(view, type);
  return (
    <div className="wl-page-insights-answer__choices">
      {(typed || ranges.length > 0) && (
        <div className="wl-page-insights-answer__picks">
          {typed && <div className="wl-page-insights-answer__type"><TypePick view={view} chosen={chosen} label={words.type} press="ins.answer.type" onPick={(next) => onPick({ type: next })} /></div>}
          {asked && ranges.length > 0 && <Choice options={ranges as unknown as ChoiceProps['options']} value={rangeIn(asked, askOf(id, sub).range ?? '')} label={words.range} press="ins.answer.range" onPick={(range) => onPick({ range })} />}
        </div>
      )}
      {of && <p className="wl-page-insights__sub" data-v="ins.answer.of" aria-live="polite">{standsSay(of, now)}</p>}
    </div>
  );
}

export function AnswerSplit({ id, view, sub, asked, now, failed, lost, again, onPick }: { id: Question; asked: Asked; now: Now; failed: string | null; again: () => void; onPick: Pick } & globalThis.Pick<TabProps, 'view' | 'sub' | 'lost'>) {
  const [all, setAll] = useKept('answer.airframes', false), drawn = splitDrawn(id as SplitQuestion, asked, view), options = splitsOf(asked), groups = useRef<HTMLDivElement>(null), before = useRef<string[] | null>(null);
  useLayoutEffect(() => {
    const had = before.current;
    before.current = null;
    if (had) [...groups.current?.querySelectorAll<HTMLElement>('[data-group]') ?? []].find((row) => !had.includes(row.dataset.group!))?.focus();
  }, [all]);
  if (!drawn || !options.length) return null;
  const { what, few, rows, signs, notes } = drawn, chosen = options.find((o) => o.id === askOf(id, sub).split);
  const shown = few && !all ? rows.filter((r) => few.ids.includes(r.id)) : rows;
  return (
    <section className="wl-page-insights__section" aria-labelledby="split">
      <h2 className="wl-page-logbook__title" id="split">{split.title}</h2>
      <div className="wl-page-insights-answer__type"><SelectBox label={words.split} placeholder="" value={chosen} options={options} words={list} press="ins.answer.split" onPick={(next) => onPick({ split: next })} /></div>
      {failed && <Failed failed={failed} lost={lost} again={again} quiet />}
      <div className="wl-page-insights-answer__groups" ref={groups} data-v="ins.answer.groups" aria-busy={now === 'reading' || undefined}>
        <p className="wl-page-insights__sub" aria-live="polite">{now === 'told' ? what : stillSplit(id as SplitQuestion, asked, view, now)}</p>
        <GroupRows rows={shown.map(({ count, ...row }) => ({ ...row, count: <Ways text={count.text} ways={count.ways} /> }))} signs={signs ?? undefined} />
      </div>
      {few && !all && rows.length > MOST && <div><Button kind="quiet" press="ins.answer.airframes" onPress={() => { before.current = few.ids; setAll(true); }}>{few.all}</Button></div>}
      {notes.map((n) => <p className="wl-page-insights__sub" key={n}>{n}</p>)}
    </section>
  );
}
