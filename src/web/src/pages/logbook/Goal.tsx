// The page of the goals, one press from Insights: what there is to choose, each with its aim and how often it was missed. A goal stands only
// when the core has said so: until then the page stays with what was chosen, and says why nothing was saved.
import { useEffect, useRef, useState } from 'react';
import { bandChoice, bandOf, bandOptions, draftOf, focusSay, goalPage, goalsOf, hasBand, NONE, nowSay, secondOf, secondOptions, withFirst, words, type Draft } from '../../stage/insights/focus.ts';
import type { GoalChoice, GoalId } from '../../state.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Icon } from '../../ui/base/Icon.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { SelectBox } from '../../ui/form/SelectBox.tsx';
import { along } from '../../ui/lib/arrows.ts';
import type { TabProps } from './tab.ts';
import { useGoals } from './useGoals.ts';

const LIST = { close: words.close, reading: words.reading, none: words.none, most: '', count: String };

export default function Goal({ view, lost, actions, again, change, up }: TabProps) {
  const { coaching } = view, { lead, rows } = goalPage(view), { busy, why, send } = useGoals({ actions, again, change });
  // The version of the goals the pilot has seen. One that arrives meanwhile must not make this draft current: only a refusal shows the newer goals.
  const [seen, see] = useState(coaching.version), [draft, setDraft] = useState<Draft>(() => draftOf(coaching)), [stale, setStale] = useState<'asked' | 'shown' | null>(null);
  if (stale === 'asked' && seen !== coaching.version) { see(coaching.version); setStale('shown'); }
  const here = useRef(true), [picked, setPicked] = useState(false);
  useEffect(() => { here.current = true; return () => { here.current = false; }; }, []);
  // Why nothing was saved stays until the next Save, with the newer goals: a change of the draft must not hide what Save would replace.
  const set = (part: Partial<Draft>) => setDraft((now) => ({ ...now, ...part }));
  const save = async (goals: GoalChoice[], pick = false) => {
    setPicked(pick);
    setStale(null);
    const end = await send(goals, seen);
    // The browser's Back may have left the page meanwhile.
    if (end === 'saved' && here.current) up();
    if (end === 'changed') setStale('asked');
  };
  const said = why ?? (lost ? words.lost : null), first = draft.first ?? NONE, still = busy && !lost;
  return (
    <>
      <section className="wl-page-insights-focus__page" aria-labelledby="goal">
        <div><Button kind="link" icon="chevron-left" press="ins.goals.back" disabled={still} onPress={up}>{words.back}</Button></div>
        <h2 className="wl-page-insights-focus__top" id="goal" tabIndex={-1}>{words.page}</h2>
        <p className="wl-page-insights-focus__lead">{coaching.open ? lead : focusSay(view).said[0]}</p>
      </section>
      {coaching.open && (
        <div className="wl-page-insights-focus__form" data-v="ins.focus.form">
          <div className="wl-page-insights-focus__rows" role="radiogroup" aria-label={words.goals} onKeyDown={(e) => { if (!busy) along(e, '[role="radio"]')?.click(); }}>
            {rows.map((r) => (
              <button type="button" className="wl-page-insights-focus__row" role="radio" key={r.id} value={r.id} aria-checked={r.id === first} tabIndex={r.id === first ? 0 : -1} data-press="ins.goals.first" disabled={busy}
                onClick={() => set(withFirst(draft, r.id === NONE ? null : r.id as GoalId))}>
                <span className="wl-page-insights-focus__sign">{r.id === first && <Icon name="check" size={18} />}</span>
                <span><b>{r.name}</b><span className="wl-page-insights-focus__aim">{r.aim}</span></span>
                <span className="wl-page-insights-focus__missed">{r.missed}{r.quiet && <span className="wl-page-insights-focus__aim">{r.quiet}</span>}</span>
              </button>
            ))}
          </div>
          {draft.first && <SelectBox label={words.second} explain={words.secondExplain} placeholder={words.noSecond} value={secondOf(draft)} options={secondOptions(coaching, draft)} words={LIST} press="ins.goals.second" disabled={busy}
            onPick={(id) => set({ second: id === NONE ? null : id as GoalId })} />}
          {hasBand(draft) && <SelectBox label={words.band} explain={words.bandExplain} placeholder={words.choose} value={bandChoice(draft.band)} options={bandOptions(coaching)} words={LIST} press="ins.goals.band" disabled={busy} onPick={(id) => set({ band: bandOf(coaching, id) ?? draft.band })} />}
          {said && <Sentence tone="failed" icon="failed" second={stale === 'shown' && why ? nowSay(coaching) : undefined}>{said}</Sentence>}
          <div className="wl-page-insights-focus__presses">
            <Button press="ins.goals.save" busy={busy && !picked} disabled={busy || lost} onPress={() => void save(goalsOf(draft))}>{words.save}</Button>
            <Button kind="quiet" press="ins.goals.save" busy={busy && picked} disabled={busy || lost} onPress={() => void save([], true)}>{words.pick}</Button>
            <Button kind="link" press="ins.goals.cancel" disabled={still} onPress={up}>{words.cancel}</Button>
          </div>
        </div>
      )}
    </>
  );
}
