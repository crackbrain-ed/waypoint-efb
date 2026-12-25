import { StepsUnder, type Step, type StepsUnderProps } from '../../line/StepsUnder.tsx';
import { flight, STAGES, STEP_WORDS, steps } from '../flight.ts';
import { InBand, measure } from '../line.tsx';
import { State } from '../State.tsx';

const LONG = 'Check the plan against the one the network has for XAMPLE1 this morning, with its alternate XEXC';
const press = { id: 'example', label: 'Start it again', icon: 'refresh', run: () => {} };
const ALL: Step[] = [
  { name: 'Open the page', state: 'done' }, { name: 'Fill in the form', state: 'work' }, { name: 'Tick the box on its page', state: 'turn' },
  { name: 'Example Tracker', state: 'failed', words: 'It closed again after 4 s.', press }, { name: 'Example Client', state: 'stopped' }, { name: 'Send', state: 'toCome' }, { name: 'Example App', state: 'unknown' },
];
const onAll = () => {};
const APPS: Omit<StepsUnderProps, 'left'> & { under: string } = {
  under: 'start', words: STEP_WORDS, work: true, onAll, before: '7 running', after: '3 to come',
  steps: [{ name: 'Example Tracker', state: 'failed', words: 'It closed again after 4 s.', press }, { name: 'Example Ground Service', state: 'work' }],
};
const starting = STAGES.start.model;

/** What has to fit over the weather: long names, six steps, a failed step with its words and its press, twelve apps, a stop at the right edge. */
const FIT: Record<string, Pick<Parameters<typeof InBand>[0], 'model' | 'steps'>> = {
  long: { model: STAGES.sent.model, steps: { ...steps('file', ['Open the network page', 'done'], [LONG, 'work'], [`Send ${LONG}`, 'stopped'])!, before: '4 done' } },
  six: { model: STAGES.book.model, steps: STAGES.book.steps },
  failed: { model: STAGES.failed.model, steps: STAGES.failed.steps },
  apps: { model: starting, steps: APPS },
  edge: { model: flight(-4, [-7, -1.9, 0.5], { busy: ['connect', 'working'] }), steps: steps('connect', ['Callsign XAMPLE1', 'done'], ['Connect', 'work'], ['Flight plan found', 'toCome']) },
};

export const views = ['states', 'focus', ...Object.keys(FIT)];
export const keys = { focus: ['Tab'] };

export default function Scene({ view = 'states' }: { view?: string }) {
  if (FIT[view]) return <InBand key={view} {...FIT[view]} />;
  if (view === 'focus') return <div className="g-states"><State name="reached by the keyboard: a press opens all the steps"><StepsUnder words={STEP_WORDS} steps={ALL.slice(0, 3)} work={false} onAll={onAll} /></State></div>;
  return (
    <div className="g-states">
      <State name="every state"><StepsUnder words={STEP_WORDS} steps={ALL} work onAll={onAll} /></State>
      <State name="to the left of its stop, with what is left out"><StepsUnder words={STEP_WORDS} steps={ALL.slice(0, 3)} before="4 done" after="5 to come" work left /></State>
    </div>
  );
}

export function check(view = 'states'): string[] {
  const wrong = FIT[view] ? measure() : [], ticks = new Map<string, string>();
  if (FIT[view]) {
    const list = document.querySelector('.wl-line__steps')?.getBoundingClientRect();
    if (!list || list.bottom > innerHeight - 124) wrong.push('the list reaches into the weather');
    if (view === 'edge' && !document.querySelector('.wl-steps-under--left')) wrong.push('the list does not stand to the left of a stop at the right edge');
  }
  for (const state of document.querySelectorAll('.wl-steps-under__state')) if (state.getBoundingClientRect().right > state.closest('.wl-steps-under')!.getBoundingClientRect().right + 1) wrong.push(`"${state.textContent}" is cut`);
  if (view === 'states') for (const step of document.querySelectorAll<HTMLElement>('.g-state:first-child .wl-steps-under__step')) {
    const tick = step.firstElementChild!, s = getComputedStyle(tick), look = [s.borderRadius, s.borderTopStyle, s.backgroundColor, s.borderTopColor === s.borderBottomColor, getComputedStyle(tick, '::after').content, s.transform === 'none' || step.dataset.state === 'work'].join(), same = ticks.get(look);
    if (same) wrong.push(`${step.dataset.state} has the tick of ${same}`);
    ticks.set(look, step.dataset.state!);
  }
  if (view === 'focus' && !document.activeElement?.matches('.wl-steps-under__all')) wrong.push('the keyboard does not reach the list');
  return wrong;
}
