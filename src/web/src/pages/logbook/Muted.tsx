// The notes that are muted, each with its end and "Switch on". A row goes only when the core has said that the note is on again.
import { useLayoutEffect, useRef, useState, useSyncExternalStore } from 'react';
import { onAgain, words, type MutedNote } from '../../stage/insights/you.ts';
import type { MuteTopic } from '../../state.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Row } from '../../ui/form/Row.tsx';
import type { TabProps } from './tab.ts';

export function Muted({ notes, lost, actions, change }: Pick<TabProps, 'lost' | 'actions' | 'change'> & { notes: readonly MutedNote[] }) {
  const [why, setWhy] = useState<{ topic: MuteTopic; says: string } | null>(null), [on, setOn] = useState<{ says: string } | null>(null), said = useRef<HTMLParagraphElement>(null);
  const running = useSyncExternalStore(actions.subscribe, actions.running).filter((r) => r.id === 'ins.unmute').map((r) => (r.args as { topic: MuteTopic }).topic);
  // The button that was pressed goes with its row: the focus goes to where it is said.
  useLayoutEffect(() => { if (on) said.current?.focus(); }, [on]);
  const turnOn = async (topic: MuteTopic) => {
    setWhy(null);
    const out = await actions.press('ins.unmute', { topic });
    if (out.end === 'done') {
      setOn({ says: onAgain(topic) });
      change({ coaching: out.answer });
    } else if (out.end === 'refused') setWhy({ topic, says: out.says });
    else if (out.end === 'lost') setWhy({ topic, says: words.lost });
  };
  return (
    <section className="wl-page-insights__section" aria-labelledby="muted">
      <h2 className="wl-page-insights-you__title" id="muted">{words.muted}</h2>
      <div data-v="you.muted">
        {notes.length ? (
          <ul>
            {notes.map(({ topic, name, until }) => (
              <Row label={name} state={until} says={why?.topic === topic ? why.says : undefined} key={topic}>
                <Button kind="link" press="ins.unmute" busy={running.includes(topic)} disabled={lost || running.includes(topic)} onPress={() => void turnOn(topic)}>{words.on}</Button>
              </Row>
            ))}
          </ul>
        ) : <p>{words.noMuted}</p>}
      </div>
      {on && <p className="wl-said" tabIndex={-1} ref={said}>{on.says}</p>}
    </section>
  );
}
