import { useState } from 'react';
import { Button } from '../../base/Button.tsx';
import { AppRows } from '../../data/AppRows.tsx';
import { StepList, type ListedStep } from '../../data/StepList.tsx';
import { Row } from '../../form/Row.tsx';
import { Switch } from '../../form/Switch.tsx';
import { State } from '../State.tsx';

const press = { open: 'example', on: 'example' }, none = () => {};
const step = (id: string, icon: string, name: string, by: string, on = true, more: Partial<ListedStep> = {}): ListedStep => ({ id, icon, name, by, on, open: false, ...more });
const rows = (
  <ul>
    <Row label="Account"><Button kind="link" press="example" onPress={none}>Example pilot</Button></Row>
    <Row label="Generate the plan for me"><Switch on press="example" onPress={none} /></Row>
    <Row label="Use my browser instead"><Switch on={false} press="example" onPress={none} /></Row>
  </ul>
);
const FLOW = [step('book', 'ticket', 'Book the flight', 'Example Air'), step('plan', 'route-plane', 'Generate the plan', 'the planner', true, { children: rows }), step('file', 'globe', 'File the plan', 'you, on the network page', false), step('start', 'power', 'Start your apps', '4 of 12 found'),
  step('connect', 'headset', 'Connect to the network', 'the client, plugin off', false, { link: { text: 'Plugins', press: 'example', onPress: none } }), step('report', 'file', 'Send the report', 'the tracker', false)];
const LONG = 'Example Extended Ground Service Tracker and Loader';

const STATES = [step('a', 'ticket', 'Book the flight', 'Example Air', false, { notes: ['What it brings is read here, before it is switched on.'] }), step('b', 'route-plane', 'Generate the plan', 'the planner', true, { word: 'By itself' }),
  step('c', 'globe', 'File the plan', 'the network', false, { state: { text: 'Not set up', tone: 'caution' }, link: { text: 'Set up', press: 'example', onPress: none } }), step('d', 'headset', 'Connect to the network', 'the client', true, { state: { text: 'Checking the sign-in' } }),
  step('e', 'file', 'Send the report', 'you', false, { still: true })];

export const views = ['flow', 'open', 'apps', 'long', 'device', 'focus', 'states'];
export const keys = { focus: ['Tab', 'Enter'] };

export default function Scene({ view = 'flow' }: { view?: string }) {
  const [steps, setSteps] = useState(() => (view === 'open' ? FLOW.map((s) => ({ ...s, open: s.id === 'plan' }))
    : view === 'apps' ? [step('start', 'power', 'Start your apps', '3 of 3 found', true, { open: true, children: <AppRows press="example" switchName={(a) => `Start ${a}`} onSwitch={none}
      order={{ onMove: none, press: { earlier: 'example', later: 'example' }, earlier: (a) => `${a} earlier`, later: (a) => `${a} later` }}
      apps={[{ id: '1', name: 'Example Sim', on: true }, { id: '2', name: 'Example Tracker', on: true }, { id: '3', name: 'Example Weather', on: false }]} /> }), step('connect', 'headset', 'Connect to the network', 'the client')]
    : view === 'long' ? [step('a', 'ticket', 'Book the flight with the airline of this evening', LONG), step('b', 'power', 'UnbrokenUnbrokenUnbrokenUnbrokenUnbroken', 'UnbrokenUnbrokenUnbrokenUnbrokenUnbroken', false), step('c', 'file', 'Being saved', 'the tracker', true, { busy: true })]
    : view === 'states' ? STATES : view === 'focus' ? FLOW.slice(1, 3) : FLOW));
  const change = (id: string, to: Partial<ListedStep>) => setSteps((all) => all.map((s) => (s.id === id ? { ...s, ...to } : s)));
  return (
    <div style={{ maxWidth: 760, padding: 24 }}>
      <State name="solid: wayPoint does it; dotted: you do">
        <div style={{ width: '100%' }}>
          <StepList steps={steps} press={press} controlName={(name) => `Let wayPoint do it: ${name}`} onOpen={(id, open) => change(id, { open })} onSwitch={(id, on) => change(id, { on })} readOnly={view === 'device' ? { on: 'On', off: 'Off' } : undefined} />
        </div>
      </State>
    </div>
  );
}

/** The switches stand in one line, a solid step differs from a dotted one in its line and its mark, and nothing leaves the list. */
export function check(view = 'flow'): string[] {
  const wrong: string[] = [], ends = new Set([...document.querySelectorAll('.wl-step-list__control')].map((s) => Math.round(s.getBoundingClientRect().right)));
  if (ends.size > 1) wrong.push(`the switches end at ${[...ends].join(', ')}`);
  for (const step of document.querySelectorAll<HTMLElement>('.wl-step-list__step')) {
    const line = getComputedStyle(step, '::before'), solid = step.dataset.on === 'true';
    if (line.content !== 'none' && line.borderLeftStyle !== (solid ? 'solid' : 'dotted')) wrong.push(`"${step.textContent}" has a ${line.borderLeftStyle} line`);
    if (step.scrollWidth > step.clientWidth + 1) wrong.push(`"${step.textContent}" is wider than the list`);
  }
  if (view === 'device' && document.querySelector('[role="switch"], [data-kind="link"], .wl-button')) wrong.push('a device has a control');
  if (view === 'focus' && document.querySelectorAll('.wl-step-list__open').length !== 1) wrong.push('Enter does not open the step');
  return wrong;
}
