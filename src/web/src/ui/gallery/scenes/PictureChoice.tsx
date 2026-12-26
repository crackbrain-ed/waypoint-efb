import { useState } from 'react';
import { PictureChoice, type Picture, type PictureChoiceProps } from '../../form/PictureChoice.tsx';
import evening from '../pictures/evening.svg?no-inline';
import morning from '../pictures/morning.svg?no-inline';

const SKY: Picture = { id: '', name: 'Sky, by time of day', sky: { colors: [[56, 96, 140], [78, 122, 160], [104, 140, 168]], ground: [24, 34, 48] } };
const OWN: Picture = { id: 'own', name: 'My picture', src: morning, removable: true };

export const views = ['choose', 'states', 'full', 'busy', 'focus'];
export const sizes: [number, number][] = [[360, 800]];
export const keys = { focus: ['Tab', 'ArrowRight'] };

const LISTS: Record<string, [Picture[], Partial<PictureChoiceProps>]> = {
  choose: [[SKY, { id: 'evening', name: 'Evening hills', src: evening }, { id: 'morning', name: 'Morning hills', src: morning }, OWN], {}],
  focus: [[SKY, { id: 'evening', name: 'Evening hills', src: evening }, OWN], {}],
  states: [[
    { id: 'evening', name: 'Evening hills', src: evening }, { id: 'gone', name: 'Not there any more', src: '/no-such-picture' }, { id: 'outside', name: 'From another address', src: 'https://example.test/a.png' },
    { id: 'long', name: 'A picture with a long name of my own that takes more than one line', src: morning, removable: true }, { id: 'reading', name: 'Reading the picture.', loading: true },
  ], { add: { text: 'Reading the picture.', press: 'example', onAdd: () => {}, busy: true } }],
  busy: [[SKY, { id: 'evening', name: 'Evening hills', src: evening }, OWN, { ...OWN, id: 'word', name: 'UnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbrokenUnbroken' }], { busy: 'own' }],
  full: [[SKY, ...[1, 2, 3, 4, 5, 6].map((n) => ({ ...OWN, id: `own-${n}`, name: `My picture ${n}`, src: n % 2 ? morning : evening }))], { full: 'Six of six' }],
};

export default function Scene({ view = 'choose' }: { view?: string }) {
  const [options, more] = LISTS[view], [value, setValue] = useState(options[view === 'focus' ? 0 : 1].id);
  return (
    // Every picture is a whole number of pixels, so that its round corners are drawn the same each time.
    <div style={{ maxWidth: 714, padding: '32px 29px' }}>
      <PictureChoice options={options} value={value} label="Behind the page" press="example" onPick={setValue}
        remove={{ text: 'Remove', press: 'example', onRemove: () => {} }} add={{ text: 'Add your own', press: 'example', onAdd: () => {} }} {...more} />
    </div>
  );
}

export function check(view?: string): string[] {
  const wrong: string[] = [], shown = [...document.querySelectorAll<HTMLImageElement>('.wl-picture-choice img')];
  for (const one of shown) if (one.complete && !one.naturalWidth) wrong.push('a picture that does not load is not a flat ground');
  for (const box of document.querySelectorAll('.wl-picture-choice__picture')) {
    const { width, height } = box.getBoundingClientRect();
    if (Math.abs(width / height - 1.6) > 0.05) wrong.push(`a picture of ${Math.round(width)} by ${Math.round(height)}`);
  }
  if (view === 'states' && shown.length !== 2) wrong.push(`${shown.length} pictures are asked for`);
  if (view === 'focus' && (document.activeElement?.textContent !== 'Evening hills' || document.activeElement.getAttribute('aria-checked') !== 'false')) wrong.push('the arrow did not only look');
  return wrong;
}
