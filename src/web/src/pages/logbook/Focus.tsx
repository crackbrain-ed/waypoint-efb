// Your focus: the goals with their count in words, and Change, which opens the sheet.
import { useRef, useState } from 'react';
import { goalsSay, words } from '../../stage/insights/focus.ts';
import { Button } from '../../ui/base/Button.tsx';
import { GoalSheet } from './GoalSheet.tsx';
import type { TabProps } from './tab.ts';

export default function Focus({ view: { coaching }, lost, actions, again, change }: TabProps) {
  const [open, setOpen] = useState(false), head = useRef<HTMLDivElement>(null);
  return (
    <section className="wl-page-insights__section" aria-labelledby="focus">
      <div className="wl-page-insights__head" ref={head}>
        <h2 className="wl-page-logbook__title" id="focus">{words.title}</h2>
        {coaching.open && <Button kind="link" press="ins.focus.change" disabled={lost && !open} onPress={() => setOpen(true)}>{words.change}</Button>}
      </div>
      <div className="wl-page-insights-form__goals" data-v="ins.focus">
        {goalsSay(coaching).map(({ id, name, count, notes }) => (
          <div key={id}>
            <p className="wl-page-insights-form__goal">{name}</p>
            {count && <p className="wl-page-logbook__quiet">{count}</p>}
            {notes.map((text) => <p className="wl-page-insights-form__note" key={text}>{text}</p>)}
          </div>
        ))}
      </div>
      {open && coaching.open && <GoalSheet head={head} coaching={coaching} lost={lost} actions={actions} again={again} change={change} onClose={() => setOpen(false)} />}
    </section>
  );
}
