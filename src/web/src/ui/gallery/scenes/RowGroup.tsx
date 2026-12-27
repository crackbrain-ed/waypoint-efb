import { useState } from 'react';
import { AppIcon } from '../../base/AppIcon.tsx';
import { Button } from '../../base/Button.tsx';
import { Icon } from '../../base/Icon.tsx';
import { Choice } from '../../form/Choice.tsx';
import { PictureChoice } from '../../form/PictureChoice.tsx';
import { Row } from '../../form/Row.tsx';
import { RowGroup } from '../../form/RowGroup.tsx';
import { Slider } from '../../form/Slider.tsx';
import { Switch } from '../../form/Switch.tsx';
import { TextField } from '../../form/TextField.tsx';
import evening from '../pictures/evening.svg?no-inline';

/** Groups of the Settings page as the mock has them, put together from the parts, as wide as in their section, and the head of the Flows page. */
export const views = ['look', 'picture', 'plugins', 'flows'];

function Look({ picture: behind }: { picture: boolean }) {
  const [theme, setTheme] = useState('dark'), [picture, setPicture] = useState('evening'), [through, setThrough] = useState(35), [still, setStill] = useState('full');
  if (!behind) {
    return (
      <RowGroup title="Look">
        <Row label="What wayPoint calls you" wide><TextField value="Example" most={20} hint="nothing" press="example" save={{ text: 'Save', name: 'Save: What wayPoint calls you' }} /></Row>
        <Row label="Theme" wide><Choice options={[{ id: 'dark', text: 'Dark' }, { id: 'light', text: 'Light' }, { id: 'pc', text: 'As Windows' }]} value={theme} press="example" onPick={setTheme} /></Row>
        <Row label="Movement" wide><Choice options={[{ id: 'full', text: 'Full' }, { id: 'less', text: 'Less' }]} value={still} press="example" onPick={setStill} /></Row>
      </RowGroup>
    );
  }
  return (
    <RowGroup title="Look">
      <Row label="Behind the page" />
      <li style={{ paddingBottom: 16 }}><PictureChoice options={[{ id: '', name: 'Sky, by time of day', icon: 'weather-sun' }, { id: 'evening', name: 'Evening hills', src: evening }]} value={picture} label="Behind the page" press="example" onPick={setPicture} add={{ text: 'Add your own', press: 'example', onAdd: () => {} }} /></li>
      <Row label="Picture shows through" wide><Slider value={through} min={10} max={60} step={5} unit="%" press="example" onMove={setThrough} onSet={() => {}} /></Row>
    </RowGroup>
  );
}

export default function Scene({ view }: { view?: string }) {
  const [on, setOn] = useState(true), [net, setNet] = useState('net');
  const plugin = <Switch on={on} press="example" onPress={setOn} />;
  return (
    <div style={{ maxWidth: 688, padding: 24 }}>
      {view === 'flows' ? (
        <Choice options={[{ id: 'net', text: 'Online', icon: 'globe' }, { id: 'off', text: 'Offline', icon: 'power' }]} value={net} label="Network" press="example" onPick={setNet} />
      ) : view === 'plugins' ? (
        <RowGroup title="Plugins" parts={[
          { title: 'Networks', rows: <Row sign={<Icon name="globe" />} label="Example network" note="Who controls where." version="plugin 1.0.14">{plugin}</Row> },
          { title: 'Apps', end: <Button kind="link" press="example" onPress={() => {}}>Start and order: Flows</Button>, rows: [1, 2].map((n) => <Row key={n} sign={<AppIcon id={(window.wlAppIcons ?? [])[n]} />} label={`Example App ${n}`} state="2.4.1" note="Started before the flight." version="plugin 1.0.14">{plugin}</Row>) },
        ]} />
      ) : <Look picture={view === 'picture'} />}
    </div>
  );
}
