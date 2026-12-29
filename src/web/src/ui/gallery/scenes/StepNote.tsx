import { StepNote, type StepNoteProps } from '../../base/StepNote.tsx';
import { State } from '../State.tsx';

const on = { onPress: () => {} };
const place = { press: 'example.open', label: 'Sign in to the network', icon: 'external', ...on }, again = { press: 'example.try', label: 'Try now', icon: 'refresh', ...on }, look = { press: 'example.look', label: 'Look again', icon: 'refresh', ...on };
const myself = { press: 'example.own', label: 'File it myself', icon: 'external', ...on }, skip = { press: 'example.skip', label: 'Skip filing', icon: 'skipped', ...on }, stop = { press: 'example.stop', label: 'Stop Dispatch', icon: 'x', ...on };

export const views = ['waits', 'asks', 'rows'];
const shown: Record<string, StepNoteProps> = {
  waits: { tone: 'working', icon: 'hourglass', state: 'Waits.', children: "Waiting for the network's data.", second: 'Then wayPoint files the plan. Since 10:02Z.', time: '0:42', outs: { without: [skip], stop: [stop] } },
  'tries again': { tone: 'caution', icon: 'refresh', state: 'Tries again.', children: 'No answer from the network. wayPoint tries again at 10:05Z, try 2 of 3.', second: 'Your plan is kept.', outs: { stop: [stop], without: [skip], on: [again] } },
  'your turn': { tone: 'turn', icon: 'hand', tag: 'Your turn', children: 'Sign in to the network again.', second: 'Your last sign-in has run out. After it, wayPoint files the plan by itself.', filled: place, outs: { on: [myself], without: [skip], stop: [stop] } },
  failed: { tone: 'failed', icon: 'failed', state: 'Went wrong.', children: 'The first app was not found.', second: 'It is no longer where wayPoint last saw it. Without it, no report will be sent.', filled: { press: 'example.find', label: 'Find the app', icon: 'search', ...on }, outs: { without: [{ ...skip, label: 'Go on without it' }], stop: [stop] } },
  skipped: { tone: 'plain', icon: 'skipped', state: 'Skipped.', children: 'Filing is skipped.', second: 'Controllers see no plan of this flight.', outs: { on: [{ ...again, label: 'Do it after all' }] } },
  'a countdown': { tone: 'working', icon: 'hourglass', state: 'Waits.', children: 'wayPoint connects you in 6 s.', quiet: { press: 'example.halt', label: 'Stop the countdown', icon: 'stopped', ...on }, outs: { stop: [stop] } },
};

export default function Scene({ view }: { view?: string }) {
  if (view === 'rows') {
    return (
      <div className="g-states g-states--one"><StepNote tone="turn" icon="hand" tag="Your turn" filled={{ press: 'example.use', label: 'Fly this one', icon: 'check', ...on }} outs={{ on: [look], without: [{ ...skip, label: 'Start a new one' }] }} second="wayPoint looked before it does anything."
        rows={[
          { icon: 'ticket', name: 'Example Air', text: 'XAMPLE1, XEXA to XEXB', at: 'read 10:01Z' }, { icon: 'route-plane', name: 'Planner', text: 'A plan for XEXA to XEXB', at: 'read 10:01Z' },
          { icon: 'globe', name: 'Network', text: 'Nothing is filed', quiet: true, at: 'read 10:01Z' }, { app: (window.wlAppIcons ?? [])[0], name: 'Tracker', text: "wayPoint doesn't know", quiet: true },
        ]}>You have a booking, XEXA to XEXB.</StepNote></div>
    );
  }
  const asks = view === 'asks';
  return <div className="g-states g-states--one">{Object.entries(shown).filter(([, note]) => ['turn', 'failed'].includes(note.tone!) === asks).map(([name, note]) => <State name={name} key={name}><StepNote {...note} /></State>)}</div>;
}

/** On a PC the button is at the right and the links are in line with the words; on a phone all stand under one another. Nothing is cut or too small for a finger. */
export function check(): string[] {
  const wrong: string[] = [], phone = matchMedia('(max-width: 700px)').matches, stacked = matchMedia('(max-width: 900px)').matches, box = (e: Element) => e.getBoundingClientRect();
  for (const note of document.querySelectorAll('.wl-step-note')) {
    const words = note.querySelector('.wl-sentence__words')!, outs = note.querySelector('.wl-step-note__outs'), filled = note.querySelector('.wl-button:not(.wl-button--link)'), name = words.textContent!.slice(0, 30);
    if (words.scrollWidth > words.clientWidth + 1) wrong.push(`"${name}" is cut`);
    const pair = !!note.querySelector('[data-pair]');
    if (outs && !pair && (phone || outs.closest('.wl-sentence')) && Math.abs(box(outs).left - box(phone ? note : words).left) > 1) wrong.push(`the links of "${name}" begin at ${Math.round(box(outs).left)}`);
    if (filled && (stacked ? box(filled).top < box(words).bottom - 12 : box(filled).right < box(note).right - 1)) wrong.push(`the button of "${name}" is not in its place`);
    if (filled && outs && phone && !pair && box(outs).top < box(filled).bottom) wrong.push(`the links of "${name}" stand over its button`);
    if (filled && outs && stacked && outs.closest('.wl-sentence')) for (const b of outs.querySelectorAll('.wl-button')) if (box(b).bottom > box(filled).top + 0.5) wrong.push(`"${b.textContent}" lies over the button of "${name}"`);
    for (const b of note.querySelectorAll('.wl-button')) if (box(b).height < 44 || box(b).right > innerWidth) wrong.push(`"${b.textContent}" is ${Math.round(box(b).height)} high and ends at ${Math.round(box(b).right)}`);
  }
  return wrong;
}
