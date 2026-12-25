// The pilot's focus goals, and the form that changes them.
import { useState } from 'react';
import { goalName, plural } from '../insights.ts';
import { noteText } from '../score.ts';
import type { Coaching, GoalChoice, GoalId, Insights, MuteTopic } from '../state.ts';
import { Panel } from './InsightsShell.tsx';
import { Select } from './Select.tsx';

export interface CoachingCalls {
  save: (goals: GoalChoice[], version: string) => void;
  unmute: (topic: MuteTopic) => void;
  busy: boolean;
}

const Squares = ({ last }: { last: boolean[] }) => (
  <ol className="wp-squares wp-squares--goal" aria-hidden="true">
    {last.map((met, i) => <li className="wp-squares__item" key={i}><span className="wp-squares__sq" data-state={met ? 'stable' : undefined} /></li>)}
  </ol>
);

/** The first goal, a second one, and the band of a landing rate goal. */
function GoalForm({ coaching, calls, close }: { coaching: Coaching; calls: CoachingCalls; close: () => void }) {
  // The one the choices were seeded from: an answer that arrives meanwhile must not make this draft current.
  const [version] = useState(coaching.version);
  const [first, setFirst] = useState<string>(coaching.goals[0]?.id ?? coaching.choices[0]);
  const [second, setSecond] = useState<string>(coaching.goals[1]?.id ?? '');
  const was = coaching.goals.find((g) => g.id === 'rate');
  const [band, setBand] = useState(`${was?.from ?? coaching.bands[0].from} ${was?.to ?? coaching.bands[0].to}`);
  const names: Record<GoalId, string> = {
    stable: 'Stable by 1,000 ft', touchdown: 'Soft or good touchdown', rate: 'Landing rate in a band', descent: 'Top of descent within 2 min of plan', pushback: 'Pushback within 45 min of Start',
  };
  const choices = coaching.choices.map((id) => ({ value: id as string, label: names[id] }));
  const chosen = [first, second].filter(Boolean) as GoalId[];
  const [from, to] = band.split(' ').map(Number);
  const row = (id: string, label: string, select: React.ReactNode) => (
    <div className="wp-field"><span className="wp-field__label" id={id}>{label}</span>{select}</div>
  );
  return (
    <div className="wp-goal">
      {row('goal-first-label', 'Goal', <Select id="goal-first" labelId="goal-first-label" choices={choices} value={first} placeholder="Choose"
        onPick={(v) => { setFirst(v); if (v === second) setSecond(''); }} />)}
      {row('goal-second-label', 'Second goal', <Select id="goal-second" labelId="goal-second-label" value={second} placeholder="No second goal"
        choices={[{ value: '', label: 'No second goal' }, ...choices.filter((c) => c.value !== first)]} onPick={setSecond} />)}
      {chosen.includes('rate') && row('goal-band-label', 'Band', <Select id="goal-band" labelId="goal-band-label" value={band} placeholder="Choose"
        choices={coaching.bands.map((b) => ({ value: `${b.from} ${b.to}`, label: `${b.from} to ${b.to} ft/min` }))} onPick={setBand} />)}
      <button type="button" className="wp-button wp-button--primary" disabled={calls.busy}
        onClick={() => { calls.save(chosen.map((id) => ({ id, from: id === 'rate' ? from : null, to: id === 'rate' ? to : null })), version); close(); }}>
        Save
      </button>
      <button type="button" className="wp-button wp-button--ghost" disabled={calls.busy} onClick={() => { calls.save([], version); close(); }}>Use wayPoint's pick</button>
      <button type="button" className="wp-button wp-button--ghost" onClick={close}>Cancel</button>
    </div>
  );
}

export function Focus({ view, calls }: { view: Insights; calls: CoachingCalls }) {
  const [editing, setEditing] = useState(false);
  const { coaching } = view;
  const change = coaching.open && !editing && (
    <span className="wp-insights__change">
      <button type="button" className="wp-button wp-button--ghost wp-button--sm" disabled={calls.busy} onClick={() => setEditing(true)}>Change</button>
    </span>
  );
  return (
    <Panel id="focus" title="Your focus" icon="target" tools={change} tight>
      {editing && coaching.open ? <GoalForm coaching={coaching} calls={calls} close={() => setEditing(false)} /> : !coaching.open ? (
        <div className="wp-goal">
          <p className="wp-goal__name">No goal yet</p>
          <p className="wp-goal__progress">Goals after 20 flights</p>
          <p className="wp-goal__note">wayPoint needs to know your own range before it suggests one. Nothing to set up.</p>
        </div>
      ) : coaching.goals.length === 0 ? (
        <div className="wp-goal">
          <p className="wp-goal__name">wayPoint can't pick a goal yet</p>
          <p className="wp-goal__note">Too few of your flights can be judged for any of them. You can still choose one with Change.</p>
        </div>
      ) : coaching.goals.map((goal) => (
        <div className="wp-goal" key={goal.id}>
          <p className="wp-goal__name">{goalName(goal)}</p>
          <div className="wp-goal__row">
            <p className="wp-goal__progress">
              {!goal.last.length ? goal.unjudged ? 'Not known yet' : 'Not enough flights yet' : goal.met ? `${goal.met} of your last ${goal.last.length}` : `Not yet in your last ${goal.last.length}`}
            </p>
            <Squares last={goal.last} />
          </div>
          {goal.unjudged > 0 && <p className="wp-goal__note">{`${plural(goal.unjudged, 'flight')} can't be judged and ${goal.unjudged === 1 ? 'is' : 'are'} not counted.`}</p>}
          {goal.try && <p className="wp-goal__note">{noteText(goal.try).line}</p>}
        </div>
      ))}
    </Panel>
  );
}
