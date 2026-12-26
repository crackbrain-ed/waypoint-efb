import { AppIcon } from '../../base/AppIcon.tsx';
import { Icon } from '../../base/Icon.tsx';
import { Choice } from '../../form/Choice.tsx';
import { Row } from '../../form/Row.tsx';
import { Slider } from '../../form/Slider.tsx';
import { Switch } from '../../form/Switch.tsx';
import { TextField } from '../../form/TextField.tsx';

export const views = ['plain', 'signs', 'long', 'unbroken'];
export const sizes: [number, number][] = [[360, 800]];

const press = 'example', on = <Switch on press={press} onPress={() => {}} />, off = <Switch on={false} press={press} onPress={() => {}} />;
const LONG = 'With this on wayPoint shows it on the PC, on the phone and in the tablet, also while another page of the sim is in front of it.';

export default function Scene({ view }: { view?: string }) {
  const app = <AppIcon id={(window.wlAppIcons ?? [])[0]} />;
  return (
    <ul style={{ maxWidth: 704, padding: 32 }}>
      {view === 'signs' ? (
        <>
          <Row sign={app} label="Example Charts" state="2.4.1" note="Charts beside the flight." version="plugin 1.0.14">{on}</Row>
          <Row sign={app} label="Example Loader" state="Not found" tone="caution" note="Fuel and passengers." version="plugin 1.0.14" />
          <Row sign={<Icon name="globe" />} label="Example network" note="Off. Flights are not looked for there." version="plugin 1.0.14">{off}</Row>
          <Row sign={<Icon name="map" />} label="Example map">{on}</Row>
        </>
      ) : view === 'unbroken' ? (
        <>
          <Row label="UnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbroken" note="UnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbroken">{on}</Row>
          <Row sign={app} label="UnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbroken" state="UnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbroken" says="UnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbroken" version="plugin 1.0.14">{off}</Row>
        </>
      ) : view === 'long' ? (
        <>
          <Row label="A setting with a label that is much longer than most of the others" note={LONG}>{on}</Row>
          <Row sign={app} label="An app with a long name that goes on for a while" state="Not found" tone="caution" note={LONG} version="plugin 1.0.14">{off}</Row>
          <Row label="Being saved" note={LONG}><Switch on busy note="Saving" press={press} onPress={() => {}} /></Row>
        </>
      ) : (
        <>
          <Row label="Wrong altimeter setting">{on}</Row>
          <Row label="My aircraft on the picture" note="Only when a picture is chosen.">{off}</Row>
          <Row label="Phone and tablet" consequence="Phones that are signed in are signed out.">{on}</Row>
          <Row label="Picture shows through" note="As far as this picture allows." wide><Slider value={40} min={10} max={40} unit="%" press={press} onMove={() => {}} onSet={() => {}} /></Row>
          <Row label="Movement" says="Not saved. wayPoint isn't answering." wide><Choice options={[{ id: 'full', text: 'Full' }, { id: 'less', text: 'Less' }]} value="full" press={press} onPick={() => {}} /></Row>
          <Row label="What wayPoint calls you" wide><TextField hint="nothing" press={press} save={{ text: 'Save', name: 'Save: What wayPoint calls you' }} /></Row>
        </>
      )}
    </ul>
  );
}

/** Every control has a name, stands inside its row, and the switches stand in one line. */
export function check(): string[] {
  const wrong: string[] = [], ends = new Set<number>();
  for (const row of document.querySelectorAll('.wl-row')) {
    const box = row.getBoundingClientRect();
    // In a section that is not shown.
    if (!box.width) continue;
    for (const control of row.querySelectorAll('[role="switch"], [role="radiogroup"], input, .wl-button')) {
      const at = control.getBoundingClientRect(), label = document.getElementById(control.getAttribute('aria-labelledby') ?? '');
      if (!control.matches('.wl-button') && label?.textContent !== row.querySelector('.wl-row__name')!.textContent) wrong.push('a control without the name of its row');
      if (at.right > box.right + 0.5 || at.left < box.left - 0.5) wrong.push(`a control of "${row.querySelector('.wl-row__name')!.textContent}" stands outside`);
      if (control.matches('[role="switch"]')) ends.add(Math.round(at.right));
    }
  }
  if (ends.size > 1) wrong.push(`the switches end at ${[...ends].join(', ')}`);
  return wrong;
}
