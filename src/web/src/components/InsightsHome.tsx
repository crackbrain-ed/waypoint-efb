import { useState } from 'react';
import { blockText, goalName, homeLead, hoursText, measure, milestoneText, MUTE_LABELS, plural, dayText, untold } from '../insights.ts';
import { noteText } from '../score.ts';
import type { Coaching, GoalChoice, GoalId, Insights, MuteTopic } from '../state.ts';
import { ScoreChart } from './Chart.tsx';
import { Icon } from './Icon.tsx';
import { Panel, type Sub } from './InsightsShell.tsx';
import { Select } from './Select.tsx';

export interface CoachingCalls {
  save: (goals: GoalChoice[], version: string) => void;
  unmute: (topic: MuteTopic) => void;
  busy: boolean;
}

export function Milestones({ items, today, rows, next }: {
  items: Insights['you']['milestones']; today: string; rows?: boolean; next?: Insights['you']['next'];
}) {
  return (
    <ul className={rows ? 'wp-milestones wp-milestones--rows' : 'wp-milestones'}>
      {items.map((m, i) => {
        const text = milestoneText(m, today);
        return (
          <li className="wp-milestone" key={`${m.kind} ${m.date} ${i}`}>
            <span className={rows ? 'wp-icon-tile' : 'wp-icon-tile wp-icon-tile--lg'}><Icon name={text.icon} /></span>
            <span className="wp-milestone__text"><span className="wp-milestone__name">{text.name}</span><span className="wp-milestone__when">{text.when}</span></span>
          </li>
        );
      })}
      {next && (
        <li className="wp-milestone" data-state="next">
          <span className="wp-icon-tile wp-icon-tile--lg"><Icon name="timer" /></span>
          <span className="wp-milestone__text"><span className="wp-milestone__name">{`${next.hours} hours`}</span><span className="wp-milestone__when">{plural(next.toGo, 'hour')} to go</span></span>
        </li>
      )}
    </ul>
  );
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
    stable: 'Stable by 1,000 ft', rate: 'Landing rate in a band', descent: 'Top of descent within 2 min of plan', pushback: 'Pushback within 45 min of Start',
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

function Focus({ view, calls }: { view: Insights; calls: CoachingCalls }) {
  const [editing, setEditing] = useState(false);
  const { coaching } = view;
  const change = coaching.open && !editing && (
    <span className="wp-insights__change">
      <button type="button" className="wp-button wp-button--ghost wp-button--sm" disabled={calls.busy} onClick={() => setEditing(true)}>Change</button>
    </span>
  );
  return (
    <Panel id="focus" title="Your focus" icon="target" tools={change}
      measure={coaching.open ? ['Focus goal', measure(view, 'Each goal is judged on your last 5 flights that can be judged for it. One that can\'t be judged is not counted.')] : undefined}>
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

export function InsightsHome({ view, onSub, calls }: { view: Insights; onSub: (sub: Sub) => void; calls: CoachingCalls }) {
  const { home, you, today, coaching } = view;
  const scored = home.scores.filter((s) => s.landing !== null);
  const latest = home.scores[home.scores.length - 1];
  const label = `Landing score and flight score for the last ${plural(home.scores.length, 'flight')}.`
    + (latest?.landing != null ? ` The latest landing: ${latest.landing}.` : '')
    + (latest?.flight != null ? ` Its flight score: ${latest.flight}.` : '');
  const registrations = view.types.reduce((n, t) => n + t.airframes.length, 0);
  const block = you.blockMinutes, median = you.rate.last10;
  const beside = (text: string) => (text ? ` (${text})` : '');
  const evening = view.evenings.median;
  const pushback = evening.value === null ? 'Dispatch to pushback: not known'
    : evening.counted < 2 ? `Dispatch to pushback: 1 evening told${beside(untold(evening))}`
    : `Median ${blockText(evening.value)} to pushback${beside(untold(evening))}`;
  const rows: [Sub['tab'], string, string, string, string][] = [
    ['you', 'user', 'You', `${plural(view.flights, 'flight')}, ${block.value === null ? 'block time not known' : `${hoursText(block.value)} h${beside(untold(block))}`}`,
      median.value === null ? 'Landing rate not known' : `Median landing rate ${Math.round(median.value)} ft/min${beside(untold(median))}`],
    ['aircraft', 'plane', 'Aircraft', `${plural(view.types.length, 'type')}, ${plural(registrations, 'airframe')}`,
      view.types[0]?.name ? `Mostly the ${view.types[0].name}` : ''],
    ['airports', 'globe', 'Airports and routes',
      `${plural(view.airports.airports.length, 'airport')}${view.imported && view.imported.airports > 0 ? `, ${view.imported.airports} only filed, imported from VATSIM` : ''}`,
      view.airports.home ? `Home: ${view.airports.home}` : ''],
    ['evenings', 'timer', 'Your evenings',
      pushback,
      view.evenings.last ? `Latest ${blockText(view.evenings.last.minutes)}` : ''],
  ];
  return (
    <>
      <p className="wp-page__lead">{homeLead(home.week, view.flights, today)}</p>
      <div className={view.flights < 5 ? 'wp-page__row wp-page__row--wide' : 'wp-page__row wp-page__row--wide wp-page__row--stretch'}>
        <Panel id="scores" title={view.flights < 5 ? 'Your scores' : 'Your scores, last 20 flights'} icon="insights"
          sub={view.flights < 5 ? 'A score starts with your fourth flight on a type. Until then, the parts.' : 'Each score comes from its parts. Open a flight to see them.'}
          measure={['Scores', measure(view, 'The landing score and the flight score of each flight, with the rolling median of the last 5. Flights without a score are not drawn.', { footer: true })]}>
          {view.flights < 5 || scored.length < 2 ? (
            <figure className="wp-chart wp-chart--lg">
              <div className="wp-chart__plot">
                <svg className="wp-chart__svg" role="img" aria-label="No score trend yet." width="100%" height="100%" focusable="false">
                  <line className="wp-chart__axis" x1="6%" x2="96%" y1="84%" y2="84%" />
                </svg>
                <p className="wp-chart__empty">
                  <b><Icon name="insights" />{view.flights < 5 ? 'Trends after 5 flights' : 'Scores start with your fourth flight on a type'}</b>
                  <span>{`You have ${view.flights}.`}</span>
                </p>
              </div>
            </figure>
          ) : <ScoreChart points={home.scores} label={label} />}
        </Panel>
        <div className="wp-page__stack">
          <Focus view={view} calls={calls} />
          <Panel id="milestones" title={view.flights < 5 ? 'First milestones' : 'Latest milestones'} icon="star"
            measure={['Milestones', measure(view, 'Firsts, streaks and round numbers from your own logbook.')]}>
            <Milestones items={you.milestones.slice(0, 3)} today={today} rows />
          </Panel>
          {coaching.muted.length > 0 && (
            <Panel id="muted" title="Muted notes" icon="mute">
              <ul className="wp-caught">
                {coaching.muted.map((m) => (
                  <li className="wp-caught__item" key={m.topic}>
                    <span className="wp-caught__when">{m.until ? `Until ${dayText(m.until, today)}` : 'For good'}</span>
                    <span className="wp-caught__what"><b>{MUTE_LABELS[m.topic]}</b></span>
                    <span className="wp-insights__change">
                      <button type="button" className="wp-button wp-button--sm" disabled={calls.busy} onClick={() => calls.unmute(m.topic)}>Turn on</button>
                    </span>
                  </li>
                ))}
              </ul>
            </Panel>
          )}
        </div>
      </div>
      {view.flights >= 5 && (
        <div className="wp-page__row wp-page__row--4">
          {rows.map(([tab, icon, title, one, two]) => (
            <a className="wp-list-row wp-list-row--interactive wp-list-row--boxed" href="#" key={tab} onClick={(e) => { e.preventDefault(); onSub({ tab }); }}>
              <span className="wp-list-row__lead"><span className="wp-icon-tile"><Icon name={icon} /></span></span>
              <span className="wp-list-row__main">
                <span className="wp-list-row__title">{title}</span>
                <span className="wp-list-row__meta">{one}</span>
                <span className="wp-list-row__meta">{two}</span>
              </span>
              <span className="wp-list-row__trail"><Icon name="chevron-right" /></span>
            </a>
          ))}
        </div>
      )}
    </>
  );
}
