import { useState } from 'react';
import { LeadValue } from '../../../base/LeadValue.tsx';
import { Sentence } from '../../../base/Sentence.tsx';
import { ValueGrid } from '../../../base/ValueGrid.tsx';
import { StepList, type ListedStep } from '../../../data/StepList.tsx';
import { Choice } from '../../../form/Choice.tsx';
import { SelectBox, type SelectOption } from '../../../form/SelectBox.tsx';
import { inWindow, Opens } from '../../Opens.tsx';
import { checkPage, isPhone, keptOf, LIST, none, Page, timeOf, TIMES } from '../../page.tsx';

/** Who does each step of a flight; `open` is the box with its line of explanation, beside a Choice. */
export const views = [...TIMES, 'open'];
export const kept = { ...keptOf(), open: [[1280, 800]] as [number, number][] };

const step = (id: string, icon: string, name: string, by: string, more: Partial<ListedStep> = {}): ListedStep => ({ id, icon, name, by, on: true, open: false, ...more });
const STEPS = [step('book', 'ticket', 'Book the flight', 'Example Air'), step('plan', 'route-plane', 'Make the plan', 'the planner'), step('file', 'globe', 'File the plan', 'the network'), step('start', 'power', 'Start your apps', '4 of 12 found'),
  step('connect', 'headset', 'Connect to the network', 'the client'), step('report', 'file', 'Send the report', 'the tracker, plugin off', { on: false, link: { text: 'Plugins', press: 'example', onPress: none } })];
const WAYS: SelectOption[] = [
  { id: 'air', text: 'Example Air', second: "the airline's own site", icon: 'ticket', group: 'Your airlines' }, { id: 'cargo', text: 'Example Cargo', second: "the airline's own site", icon: 'ticket', group: 'Your airlines', disabled: 'signed out' },
  { id: 'own', text: 'My own route', second: 'the planner', icon: 'route', group: 'Without an airline' }, { id: 'free', text: 'Free flight', second: 'no plan', icon: 'flight', group: 'Without an airline' }];

export default function Scene({ view }: { view?: string }) {
  const [steps, setSteps] = useState(STEPS), [net, setNet] = useState('net'), change = (id: string, to: Partial<ListedStep>) => setSteps((all) => all.map((s) => (s.id === id ? { ...s, ...to } : s)));
  return (
    <Page time={timeOf(view)} place="flows" clock="09:50Z" net={['notYet', 'Not online yet', 'Not online']}>
      <div className="g-page wl-page-flows">
        <div className="g-page__head">
          <ValueGrid lead={<LeadValue wire="does" label="wayPoint does" figure="5" unit="of 6 steps" />} />
          <div className="g-page__side">
            <Opens now={view === 'open'}><SelectBox label="Fly with" value={{ id: 'air', text: 'Example Air' }} icon="ticket" placeholder="Choose" explain="Decides who books and where the plan comes from." options={WAYS} words={LIST} press="example" onPick={none} /></Opens>
            <Choice label="Network" options={[{ id: 'net', text: 'Online', icon: 'globe' }, { id: 'off', text: 'Offline', icon: 'power' }]} value={net} press="example" onPick={setNet} />
          </div>
        </div>
        <Sentence>Yours: send the report.</Sentence>
        <StepList steps={steps} press={{ open: 'example', on: 'example' }} controlName={(name) => `Let wayPoint do it: ${name}`} onOpen={(id, open) => change(id, { open })} onSwitch={(id, on) => change(id, { on })} />
      </div>
    </Page>
  );
}
export const check = (view?: string) => [...checkPage(), ...(view === 'open' ? inWindow(isPhone() ? '.wl-bottom-sheet' : '.wl-popover') : [])];
