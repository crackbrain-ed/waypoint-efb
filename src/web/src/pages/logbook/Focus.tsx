// For the next flight: one thing, how often it was missed, and the flights it is counted over to pick from. Change opens the page of the goals.
import { useLayoutEffect, useRef, useState } from 'react';
import { focusSay, words, type FocusDrawing, type GoalSay } from '../../stage/insights/focus.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { GateDots } from '../../ui/data/GateDots.tsx';
import { TrendLine } from '../../ui/data/TrendLine.tsx';
import type { TabProps } from './tab.ts';
import { useGoals } from './useGoals.ts';
import { useKept } from './useKept.ts';
import { Ways } from './Ways.tsx';

const OPEN = { text: words.open, press: 'ins.focus.open' };

/** The points. Without a choice the newest is picked. */
function Points({ drawing, of, onOpen }: { drawing: FocusDrawing; of: string; onOpen: (id: string) => void }) {
  const [picked, pick] = useKept<string | null>(`focus.${of}`, null), flown = drawing.kind === 'dots' ? drawing.points : drawing.kind === 'gates' ? drawing.flights : [], value = flown.find((f) => f.id === picked)?.id ?? flown.at(-1)?.id ?? '';
  const by = { value, press: 'ins.focus.pick', onPick: pick, onOpen, open: OPEN };
  if (drawing.kind === 'alone') return <p>{drawing.said} <Button kind="link" beside press={OPEN.press} onPress={() => onOpen(drawing.id)}>{OPEN.text}</Button></p>;
  if (drawing.kind === 'dots') return <TrendLine {...drawing.chart} {...by} label={() => drawing.label} points={drawing.points} />;
  const { label, flights, rows, head, words: said, newest } = drawing;
  return <GateDots whole label={() => label} empty="" flights={flights} rows={rows} head={head} words={said} newest={newest} pick={by} />;
}

export default function Focus({ view, lost, actions, again, change, down }: TabProps) {
  const { goals, said, change: canChange } = focusSay(view), { busy, why, send } = useGoals({ actions, again, change }), place = useRef<HTMLElement>(null), [made, setMade] = useState(false);
  // What was pressed is gone once the goal is the pilot's: the focus goes to the press beside it.
  useLayoutEffect(() => {
    if (!made) return;
    setMade(false);
    if ((document.activeElement ?? document.body) === document.body) place.current?.querySelector<HTMLElement>('[data-press="ins.focus.change"]')?.focus({ preventScroll: true });
  }, [made]);
  const make = async (goal: GoalSay) => { if (await send([goal.make!], view.coaching.version) === 'saved') setMade(true); };
  const changes = canChange && <Button kind="quiet" press="ins.focus.change" disabled={lost} onPress={() => down({ tab: 'home', page: 'goal' })}>{words.change}</Button>;
  return (
    <section className="wl-page-insights-focus" aria-labelledby="focus" ref={place}>
      <h2 className="wl-page-insights-focus__title" id="focus">{words.title}</h2>
      {said.length > 0 && <div data-v="ins.focus">{said.map((text) => <p className="wl-page-insights-focus__lead" key={text}>{text}</p>)}</div>}
      {goals.map((goal, i) => (
        <div className="wl-page-insights-focus__goal" key={goal.id}>
          <div data-v="ins.focus">
            <h3 className="wl-page-insights-focus__name">{goal.name}</h3>
            {goal.lines.map((text, n) => <p className="wl-page-insights-focus__lead" key={text}><Ways text={text} ways={goal.ways[n]} /></p>)}
            {goal.quiet && <p className="wl-page-insights-focus__quiet">{goal.quiet}</p>}
            {why && i === 0 && <Sentence tone="failed" icon="failed">{why}</Sentence>}
            <div className="wl-page-insights-focus__presses">
              {goal.make && <Button kind="quiet" press="ins.goals.save" busy={busy} disabled={busy || lost} onPress={() => void make(goal)}>{words.make}</Button>}
              {i === 0 && changes}
              {goal.ask && <div className="wl-page-insights-focus__ask"><Button kind="link" press="ins.focus.question" onPress={() => down({ tab: 'home', q: goal.ask!.q })}>{goal.ask.text}</Button></div>}
            </div>
          </div>
          {goal.drawing && <div className="wl-page-insights-focus__points" data-v="ins.focus.points"><Points drawing={goal.drawing} of={goal.id} onOpen={(flight) => down({ tab: 'logbook', flight })} key={goal.id} /></div>}
        </div>
      ))}
      {goals.length === 0 && why && <Sentence tone="failed" icon="failed">{why}</Sentence>}
      {goals.length === 0 && canChange && <div>{changes}</div>}
    </section>
  );
}
