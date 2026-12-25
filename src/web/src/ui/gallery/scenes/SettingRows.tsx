import { SettingRows, type Setting } from '../../form/SettingRows.tsx';
import { check as rows } from './Row.tsx';

export const views = ['controls', 'open', 'saving', 'refused'];

const args = {}, text = { kind: 'field', press: 'example', args, type: 'text', value: 'example-pilot', text: 'Save', name: 'Save: Pilot name' } as const, words = { saving: 'Saving', saved: 'Saved' };
const controls: Setting[] = [
  { key: 'one', sign: { icon: 'globe' }, label: 'Example Network', note: 'Who is online.', version: 'plugin 1.0.14', control: { kind: 'switch', press: 'example', args, name: 'Use Example Network', on: true } },
  { key: 'two', sign: { icon: 'route' }, label: 'Example Planner', links: [{ press: 'example', args, text: 'Sign-in needed' }], note: 'The plan and its waypoints.', version: 'plugin 1.0.14', control: { kind: 'switch', press: 'example', args, name: 'Use Example Planner', on: false } },
  { key: 'three', label: 'Example account', note: 'example-pilot, signed in', control: { kind: 'button', press: 'example', args, text: 'Change', name: 'Change: Example account', opens: false } },
  { key: 'four', label: 'Pilot name', note: 'The name on your account page.', wide: true, control: text },
  { key: 'five', label: 'Airline', wide: true, control: { kind: 'box', press: 'example', args, value: 'a', hint: 'Choose', options: [{ id: 'a', text: 'Example Air' }], close: 'Close', none: 'None fits' } },
];
const open: Setting[] = [{
  ...controls[2], control: { kind: 'button', press: 'example', args, text: 'Close', name: 'Close: Example account', opens: true },
  under: [controls[3], { key: 'where', label: '', steps: { press: { press: 'example', args, text: 'Where do I find it?', opens: true }, list: ['Sign in there in your browser.', 'Copy the number at the top.'], cant: "Can't find it? It is in the first email you got.", link: null } }, { key: 'sign', label: 'Sign-in', state: 'Not signed in', tone: 'caution', control: { kind: 'button', press: 'example', args, text: 'Sign in', quiet: true } }],
}];

export default function Scene({ view }: { view?: string }) {
  const said = { key: 'four', text: 'No pilot has this name.' };
  return (
    <ul style={{ maxWidth: 704, padding: 32 }}>
      <SettingRows rows={view === 'open' ? open : controls} words={words} onPress={() => {}} busy={view === 'saving' ? new Set(['one', 'four']) : undefined} said={view === 'refused' ? said : undefined} />
      {view === 'refused' && <SettingRows rows={[{ ...controls[0], key: 'six' }]} words={words} onPress={() => {}} said={{ key: 'six', text: 'Your settings could not be saved. Nothing was changed.' }} />}
    </ul>
  );
}

export const check = (): string[] => rows().filter((w) => !w.startsWith('a control without'));
