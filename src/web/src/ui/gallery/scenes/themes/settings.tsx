import { useState } from 'react';
import { Choice } from '../../../form/Choice.tsx';
import { PictureChoice } from '../../../form/PictureChoice.tsx';
import { Row } from '../../../form/Row.tsx';
import { RowGroup } from '../../../form/RowGroup.tsx';
import { SelectBox } from '../../../form/SelectBox.tsx';
import { Slider } from '../../../form/Slider.tsx';
import { Switch } from '../../../form/Switch.tsx';
import { TextField } from '../../../form/TextField.tsx';
import { checkPage, keptOf, LIST, none, Page, timeOf, TIMES } from '../../page.tsx';
import bright from '../../pictures/bright.svg?no-inline';
import dark from '../../pictures/dark.svg?no-inline';
import evening from '../../pictures/evening.svg?no-inline';
import morning from '../../pictures/morning.svg?no-inline';

/**
 * Settings, Look, over the sky of three times of day and over a picture. A picture shows through as far as every word can still be
 * read on it: 60 at most, and much less where it is the other way round than the theme.
 */
const BEHIND: Record<string, { src: string; name: string; most: { dark: number; light: number } }> = {
  bright: { src: bright, name: 'Snow', most: { dark: 5, light: 60 } }, dark: { src: dark, name: 'Night', most: { dark: 60, light: 20 } },
};
export const views = [...TIMES, ...Object.keys(BEHIND)];
export const kept = { ...keptOf(), bright: [], dark: [] };

export default function Scene({ view = 'low' }: { view?: string }) {
  const theme = document.documentElement.getAttribute('data-wl-theme') === 'light' ? 'light' : 'dark', behind = BEHIND[view], most = behind?.most[theme] ?? 60;
  const [look, setLook] = useState<string>(theme), [still, setStill] = useState('full'), [on, setOn] = useState(true), [through, setThrough] = useState(most);
  const pictures = [{ id: '', name: 'Sky, by time of day', sky: { colors: [[56, 96, 140], [78, 122, 160], [104, 140, 168]] as const, ground: [24, 34, 48] as const } }, { id: 'evening', name: 'Evening hills', src: evening }, { id: 'morning', name: 'Morning hills', src: morning }, ...Object.entries(BEHIND).map(([id, { name, src }]) => ({ id, name, src }))];
  return (
    <Page time={behind ? 'day' : timeOf(view)} place="settings" clock="09:50Z" net={['notYet', 'Not online yet', 'Not online']} picture={behind && { src: behind.src, veil: 1 - through / 100 }}>
      <RowGroup title="Look">
        <Row label="What wayPoint calls you" wide><TextField hint="nothing" press="example" save={{ text: 'Save', name: 'Save: What wayPoint calls you' }} /></Row>
        <Row label="Theme" wide><Choice options={[{ id: 'dark', text: 'Dark' }, { id: 'light', text: 'Light' }, { id: 'pc', text: 'As Windows' }]} value={look} press="example" onPick={setLook} /></Row>
        <Row label="Behind the page" />
        <li><PictureChoice options={pictures} value={behind ? view : ''} label="Behind the page" press="example" onPick={none} add={{ text: 'Add your own', press: 'example', onAdd: none }} /></li>
        {behind && <>
          <Row label="Picture shows through" note="As far as this picture allows." wide><Slider value={through} min={Math.min(10, most - 5)} max={most} step={5} unit="%" press="example" onMove={setThrough} onSet={none} /></Row>
          <Row label="Accent over the picture"><SelectBox label="Accent over the picture" value={{ id: 'theme', text: "The theme's" }} placeholder="Choose" options={[{ id: 'theme', text: "The theme's" }]} words={LIST} press="example" onPick={none} /></Row>
        </>}
        <Row label="Movement" wide><Choice options={[{ id: 'full', text: 'Full' }, { id: 'less', text: 'Less' }]} value={still} press="example" onPick={setStill} /></Row>
      </RowGroup>
      <RowGroup title="Window"><Row label="Start with Windows"><Switch on={on} press="example" onPress={setOn} /></Row><Row label="Keep on top"><Switch on={false} press="example" onPress={none} /></Row></RowGroup>
    </Page>
  );
}
export const check = checkPage;
