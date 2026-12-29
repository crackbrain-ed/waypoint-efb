// An action wayPoint does itself, as its small steps, by the core's word only: a row of the map of the activities and the core's state
// give what is done, at work and to come. A state the row does not know is "at work", with no step done.
import type { ActivityId } from '../wire/rows.ts';

/** What is needed of a row of the map (wire/activities.ts). */
export interface ActivityMap {
  steps: readonly { name: string; at: readonly string[]; by?: string }[];
  done: readonly string[]; yours: readonly string[]; failed: readonly string[]; stopped: readonly string[]; aside?: readonly string[];
  moves: { dots: string } | { rings: string } | 'the ring on the control' | 'nothing';
  does?: string;
}
/** The map, which the page hands in: a stage knows no file of the maps. */
export type Activities = Readonly<Partial<Record<ActivityId, ActivityMap>>>;
export type StepState = 'toCome' | 'work' | 'done' | 'turn' | 'failed' | 'stopped' | 'unknown';
export interface Step { name: string; state: StepState }
export interface Activity {
  /** Where the whole action stands. */
  state: 'work' | 'turn' | 'failed' | 'stopped' | 'done';
  steps: Step[];
  /** What moves on the line, and only while it is at work. */
  moves: ActivityMap['moves'];
}

/**
 * `at`: the core's state, null where it does not say. `told`: for the steps that another reader tells (`by`), what that one says.
 * Null where the action is not under way.
 */
export function activityOf(row: ActivityMap, at: string | null, told: Readonly<Record<string, 'work' | 'done' | undefined>> = {}): Activity | null {
  if (at !== null && row.aside?.includes(at)) return null;
  const ended = at === null ? null : row.done.includes(at) ? 'done' : row.yours.includes(at) ? 'turn' : row.failed.includes(at) ? 'failed' : row.stopped.includes(at) ? 'stopped' : null;
  const all = (state: StepState): Step[] => row.steps.map(({ name }) => ({ name, state }));
  if (ended === 'done') return { state: 'done', steps: all('done'), moves: 'nothing' };
  // The core says that it stands still and not at which step, so no step is marked, and none is said to be done.
  if (ended) return { state: ended, steps: all('toCome'), moves: 'nothing' };
  // A state nobody knows: something runs, and that is all that is said.
  if (at !== null && !row.steps.some((s) => s.at.includes(at))) return { state: 'work', steps: all('toCome'), moves: row.moves };
  let work = -1, done = -1;
  row.steps.forEach((step, i) => {
    const says = step.by && told[step.by];
    if (says === 'done') done = i;
    else if (says === 'work' || (at !== null && step.at.includes(at))) work = i;
  });
  const last = row.steps.length - 1;
  if (last >= 0 && done === last) return { state: 'done', steps: all('done'), moves: 'nothing' };
  if (work <= done && done >= 0) work = done + 1;
  return { state: 'work', steps: row.steps.map(({ name }, i) => ({ name, state: i < work ? 'done' : i === work ? 'work' : 'toCome' })), moves: row.moves };
}

/** The steps that are drawn, and how many are left out, by what they are: those done stand above the list, the others below it. */
export interface ShortList<S extends Step> { shown: S[]; hidden: { done: number; toCome: number; stopped: number } }
/**
 * Fits the steps into so many rows. A failed step, one nobody can tell of, one that is the pilot's turn and the one at work are always there, also where that is
 * more than the rows hold, and so is what `asked` names. Then come those nearest to the one at work.
 */
export function shortened<S extends Step>(steps: readonly S[], rows: number, asked: (s: S) => boolean = () => false): ShortList<S> {
  const always = (s: S) => s.state === 'failed' || s.state === 'turn' || s.state === 'work' || s.state === 'unknown' || asked(s);
  const first = (...states: StepState[]) => steps.findIndex((s) => states.includes(s.state));
  const middle = [first('work'), first('turn', 'failed', 'unknown'), first('toCome'), steps.length - 1].find((i) => i >= 0) ?? 0;
  const keep = new Set(steps.flatMap((s, i) => (always(s) ? [i] : [])));
  const near = steps.map((_, i) => i).filter((i) => !keep.has(i)).sort((a, b) => Math.abs(a - middle) - Math.abs(b - middle) || a - b);
  for (const i of near.slice(0, Math.max(0, rows - keep.size))) keep.add(i);
  const left = steps.filter((_, i) => !keep.has(i)), count = (state: StepState) => left.filter((s) => s.state === state).length;
  return { shown: steps.filter((_, i) => keep.has(i)), hidden: { done: count('done'), toCome: count('toCome'), stopped: count('stopped') } };
}
