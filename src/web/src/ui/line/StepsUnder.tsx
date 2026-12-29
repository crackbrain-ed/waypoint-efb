import { Button } from '../base/Button.tsx';
import { Tag } from '../base/Tag.tsx';

export type StepState = 'toCome' | 'work' | 'done' | 'turn' | 'failed' | 'stopped' | 'unknown';
export interface Step {
  name: string;
  state: StepState;
  /** Why it failed, or what the pilot has to do. */
  words?: string;
  /** What is said beside the name, where the state has words of its own. `seen`: it is drawn too. */
  said?: string;
  seen?: boolean;
  press?: { id: string; label: string; icon?: string; run: () => void; disabled?: boolean; busy?: boolean };
}
/** The list has no words of its own. */
export interface StepsWords {
  /** What is said of a step beside its name. Failed, stopped and not known are drawn too; the others are seen by their tick. */
  states: Record<StepState, string>;
  /** The tag before the step that waits for the pilot. */
  turn: string;
  /** The name of the press on the list. */
  all: string;
}
export interface StepsUnderProps {
  words: StepsWords;
  steps: readonly Step[];
  /** What is left out above and below, with its word: "4 done", "5 to come". */
  before?: string;
  after?: string;
  /** Something is really being done: the tick of the step at work turns. */
  work: boolean;
  /** A press on the list: all the steps. */
  onAll?: () => void;
  /** The list stands to the left of its stop. */
  left?: boolean;
}

const SEEN: readonly StepState[] = ['failed', 'stopped', 'unknown'];
const isSeen = (s: Step): boolean => !!s.seen || SEEN.includes(s.state), tagged = (s: Step): boolean => s.state === 'turn' && !s.said;

const ROW = 28, PRESS = 52, LETTER = 8.6, TICK = 28;
/** How high and wide the list is at most, before it is drawn. */
export function stepsSize({ steps, words, before, after, onAll }: Pick<StepsUnderProps, 'steps' | 'words' | 'before' | 'after' | 'onAll'>): { height: number; width: number } {
  const own = (s: Step) => ROW + (s.words ? 20 : 0) + (s.press ? PRESS : 0), said = (s: Step) => s.name.length + (isSeen(s) ? (s.said ?? words.states[s.state]).length + 2 : tagged(s) ? words.turn.length + 3 : 0);
  return {
    height: Math.max(onAll ? 44 : 0, steps.reduce((sum, s) => sum + own(s), 0) + (before ? ROW : 0) + (after ? ROW : 0)),
    width: TICK + Math.max(...steps.map((s) => Math.max(said(s) * LETTER, (s.words?.length ?? 0) * LETTER, s.press ? s.press.label.length * 10 + 70 : 0)), (before?.length ?? 0) * LETTER, (after?.length ?? 0) * LETTER, 0),
  };
}

/** The small steps of an action, under their stop. It draws what it is given: what is left out was left out before, and is counted. */
export function StepsUnder({ steps, words, before, after, work, onAll, left = false }: StepsUnderProps) {
  const now = steps.find((s) => s.state === 'work') ?? steps.find((s) => s.state === 'turn' || s.state === 'failed' || s.state === 'unknown');
  return (
    <div className={`wl-steps-under__whole${onAll ? ' wl-steps-under__whole--press' : ''}`} onClick={onAll && (() => onAll())}>
      {/* The press of the keyboard and the screen reader; the finger may press anywhere on the list. */}
      {onAll && <button type="button" className="wl-steps-under__all" data-press="steps.all" aria-label={words.all} />}
      <ol className={left ? 'wl-steps-under wl-steps-under--left' : 'wl-steps-under'} data-work={work ? 'on' : 'off'}>
        {before && <li className="wl-steps-under__count">{before}</li>}
        {steps.map((s, i) => (
          <li className="wl-steps-under__step" data-state={s.state} key={i}>
            <span className="wl-steps-under__tick" aria-hidden="true" />
            <div className="wl-steps-under__words">
              <p className="wl-steps-under__name">{tagged(s) && <span className="wl-steps-under__turn"><Tag tone="turn">{words.turn}</Tag> </span>}<span className="wl-steps-under__cut">{s.name}</span>{!tagged(s) && <span className={isSeen(s) ? 'wl-steps-under__state' : 'wl-said'}>, {s.said ?? words.states[s.state]}</span>}</p>
              {s.words && <p className="wl-steps-under__why">{s.words}</p>}
              {s.press && <div className="wl-steps-under__press" onClick={(e) => e.stopPropagation()}><Button kind="quiet" icon={s.press.icon} press={s.press.id} disabled={s.press.disabled} busy={s.press.busy} onPress={s.press.run}>{s.press.label}</Button></div>}
            </div>
          </li>
        ))}
        {after && <li className="wl-steps-under__count">{after}</li>}
      </ol>
      <p className="wl-said" role="status">{now ? `${now.name}, ${now.said ?? words.states[now.state]}` : ''}</p>
    </div>
  );
}
