// Saving the goals, from Insights and from their page. A goal stands only when the core has said so. Its answer shows at once; everything else
// that names the goals is read again after it, and no press waits for that.
import { useState, useSyncExternalStore } from 'react';
import { words } from '../../stage/insights/focus.ts';
import type { GoalChoice } from '../../state.ts';
import type { Outcome } from '../../wire/actions.ts';
import type { TabProps } from './tab.ts';

/** Why nothing was saved. Null where something else says it, as the lock does. */
const whyNot = (out: Outcome<unknown>): string | null => (out.end === 'refused' ? out.says : out.end === 'lost' ? words.lost : out.end === 'dropped' ? words.other : null);

export function useGoals({ actions, again, change }: Pick<TabProps, 'actions' | 'again' | 'change'>) {
  const [why, setWhy] = useState<string | null>(null), running = useSyncExternalStore(actions.subscribe, actions.running).find((r) => r.id === 'ins.goals.save');
  /** `version`: the goals the pilot has seen. `changed`: they were changed elsewhere, so nothing was saved and they are read anew. */
  const send = async (goals: GoalChoice[], version: string): Promise<'saved' | 'changed' | 'not'> => {
    setWhy(null);
    const out = await actions.press('ins.goals.save', { goals, version });
    if (out.end === 'done') { change({ coaching: out.answer }); again(); return 'saved'; }
    setWhy(whyNot(out));
    if (out.end !== 'refused' || out.code !== 'coaching-changed') return 'not';
    again();
    return 'changed';
  };
  return { busy: !!running, sent: running ? (running.args as { goals: GoalChoice[] }).goals : null, why, send };
}
