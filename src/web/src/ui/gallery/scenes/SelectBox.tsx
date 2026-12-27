import { Row } from '../../form/Row.tsx';
import { LineOrBox, SelectBox, type SelectBoxProps, type SelectOption } from '../../form/SelectBox.tsx';
import { inWindow, Opens } from '../Opens.tsx';
import { State } from '../State.tsx';

const words = { close: 'Close', reading: 'Reading the list.', none: 'Nothing matches.', most: 'Type to find more.', count: (n: number) => `${n} rows` };
const AIRCRAFT: SelectOption[] = [
  { id: 'a', text: 'XX-AAA', second: 'Example Twinjet, XTWN', note: 'in your sim' }, { id: 'b', text: 'XX-AAB', second: 'Example Twinjet, XTWN', disabled: 'booked by someone' },
  { id: 'c', text: 'XX-AAC', second: 'Example Trijet, XTRI', note: 'not in your sim' }];
const AIRLINES: SelectOption[] = [
  { id: 'a', text: 'Example Air', second: 'the airline\'s own site', icon: 'ticket', group: 'Your airlines' }, { id: 'b', text: 'Example Cargo', second: 'the airline\'s own site', icon: 'ticket', group: 'Your airlines', disabled: 'signed out' },
  { id: 'c', text: 'My own route', second: 'the planner', icon: 'route', group: 'Without an airline' }];
const SEVEN = ['Start of descent', 'Speed at 1,000 ft', 'Touchdown', 'Past the threshold', 'Off the centreline', 'Air time without wind', 'Dispatch to off blocks'].map((text) => ({ id: text, text }));
const LONG = 'EXAMPLE PROFILE WITH A VERY LONG NAME THAT DOES NOT FIT INTO ITS BOX';
const common = { placeholder: 'Choose', words, press: 'example', onPick: () => {}, options: AIRCRAFT, label: 'Aircraft' };
const search = { hint: 'Registration or type' }, chosen = { id: 'a', text: 'XX-AAA', second: 'XTWN' };

const OPEN: Record<string, Partial<SelectBoxProps>> = {
  aircraft: { search, need: true }, chosen: { value: chosen, explain: 'The aircraft that is booked for this flight.' },
  services: { label: 'Fly with', options: AIRLINES, value: { id: 'a', text: 'Example Air' }, icon: 'ticket' },
  many: { search, options: Array.from({ length: 500 }, (_, i) => ({ id: String(i), text: `XAMPLE${i + 1}`, second: 'XEXA to XEXB' })), value: { id: '90', text: 'XAMPLE91' }, label: 'Flight' },
  loading: { loading: true }, again: { value: chosen, again: { said: 'Read 09:50Z.', text: 'Read again', name: 'Read again', press: 'example', onAgain: () => {} } }, failed: { failed: { text: 'The list could not be read.', again: 'Read again', press: 'example', onAgain: () => {} } }, empty: { options: [], empty: 'No aircraft here.' },
  refused: { label: 'Alternate', options: [], search: { hint: 'Four letters' }, empty: 'Type an airport.', free: { check: () => 'Four letters, like XEXC.', onTake: () => {} } },
  long: { label: 'Profile', value: { id: 'l', text: LONG }, options: [{ id: 'l', text: LONG, second: `${LONG}, ${LONG}`, note: 'a long note at the right' }, { id: 'd', text: 'Default' }] },
};
export const views = ['states', 'conditions', 'line', ...Object.keys(OPEN)];

export default function Scene({ view = 'states' }: { view?: string }) {
  const open = OPEN[view];
  if (open) return <div style={{ padding: 32, maxWidth: 300 }}><Opens typed={view === 'refused' ? 'XE' : undefined}><SelectBox {...common} {...open} /></Opens></div>;
  if (view === 'line') return <div style={{ padding: 32 }}><LineOrBox {...common} label="Show" options={SEVEN} value={SEVEN[5]} /></div>;
  if (view === 'conditions') return <div className="g-states"><State name="a condition: any, and one that is set"><div className="g-row"><SelectBox {...common} label="Approach" value={{ text: 'Any' }} chosen={false} /><SelectBox {...common} label="Start of descent" value={{ text: 'More than 2 min late' }} chosen /></div></State></div>;
  return (
    <div className="g-states">
      <State name="chosen"><SelectBox {...common} value={chosen} /></State>
      <State name="missing"><SelectBox {...common} need /></State>
      <State name="a service, with its sign"><SelectBox {...common} label="Fly with" icon="ticket" value={{ text: 'Example Air', second: 'the airline\'s own site' }} /></State>
      <State name="its list is read"><SelectBox {...common} loading /></State>
      <State name="with a unit"><SelectBox {...common} label="Off blocks" value={{ text: '10:03', unit: 'Z' }} /></State>
      <State name="disabled"><SelectBox {...common} value={chosen} disabled /></State>
      <State name="a long value"><SelectBox {...common} label="Profile" value={{ text: LONG }} /></State>
      <State name="in a row"><Row label="Wind unit"><SelectBox {...common} label="Wind unit" value={{ text: 'Knots' }} /></Row></State>
    </div>
  );
}

export function check(view = 'states'): string[] {
  const wrong: string[] = [];
  for (const box of document.querySelectorAll('.wl-select-box')) if (box.getBoundingClientRect().right > innerWidth) wrong.push('a box leaves the window');
  const line = document.querySelector('.wl-choice--line'), row = line?.getBoundingClientRect();
  if (row && [...line!.children].some((o) => o.getBoundingClientRect().right > row.right || o.scrollWidth > o.clientWidth + 1)) wrong.push('an option leaves its line');
  if (row && row.right > innerWidth) wrong.push('the line leaves the window');
  if (!OPEN[view]) return wrong;
  wrong.push(...inWindow(innerWidth <= 700 ? '.wl-bottom-sheet' : '.wl-popover'));
  const list = document.querySelector('.wl-select-box__list')!, on = list.querySelector('[aria-selected="true"]'), at = list.getBoundingClientRect();
  if (list.scrollWidth > list.clientWidth) wrong.push('a row is wider than the list');
  if (on && (on.getBoundingClientRect().top < at.top - 1 || on.getBoundingClientRect().bottom > at.bottom + 1)) wrong.push('the chosen row is out of sight');
  if (view === 'many' && list.scrollHeight <= list.clientHeight) wrong.push('nothing scrolls');
  return wrong;
}
