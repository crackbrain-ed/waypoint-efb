import { useState } from 'react';
import { Row } from '../../form/Row.tsx';
import { RowGroup } from '../../form/RowGroup.tsx';
import { Switch } from '../../form/Switch.tsx';
import { Sections } from '../../shell/Sections.tsx';
import { seen, underTitle } from '../page.tsx';

const ROWS = Array.from({ length: 24 }, (_, i) => `Example ${i + 1}`);
const one = (id: string, name: string, icon: string) => ({ id, name, icon, rows: <RowGroup title={name}>{ROWS.map((label) => <Row key={label} label={label}><Switch on press="example" label={label} onPress={() => {}} /></Row>)}</RowGroup> });
const groups = [[one('look', 'Look', 'palette'), one('window', 'Window', 'window')], [one('plugins', 'Plugins', 'plug'), one('phone', 'Phone and tablet', 'devices')]];

function Page({ at, shown }: { at: string; shown: boolean }) {
  const [value, setValue] = useState(at), [open, setOpen] = useState(shown);
  return (
    <div style={{ display: 'grid', height: 560, overflow: 'hidden' }}>
      <Sections groups={groups} value={value} open={open} press="example" label="Sections" back={{ name: 'Back to the list', press: 'example', onPress: () => setOpen(false) }} onPick={(id) => { setValue(id); setOpen(true); }} />
    </div>
  );
}

export const views = ['list', 'open', 'focus'];
export const keys = { focus: ['Tab', 'ArrowDown'] };

export default function Scene({ view = 'list' }: { view?: string }) {
  return <Page at="look" shown={view === 'open'} />;
}

/** The one shown has bold words, a stroke and a ground, the others have none of them; alone the list has no mark, and the name stays while the rows scroll. */
export function check(): string[] {
  const wrong: string[] = [], alone = innerWidth <= 700;
  for (const entry of seen('.wl-sections__entry')) {
    const here = entry.getAttribute('aria-current') === 'true', stroke = getComputedStyle(entry, '::before'), name = entry.textContent;
    if ((getComputedStyle(entry).fontWeight === '700') !== here) wrong.push(`"${name}": not told by its weight`);
    if (here ? !(parseFloat(stroke.width) === 4 && parseFloat(stroke.height) >= 24) : stroke.content !== 'none') wrong.push(`"${name}": not told by its stroke`);
    if (entry.scrollWidth > entry.clientWidth || entry.getBoundingClientRect().height > (alone ? 57 : 44)) wrong.push(`"${name}" is cut or broken`);
  }
  if (alone && seen('.wl-sections__list').length + seen('.wl-sections__one').length !== 1) wrong.push('the list and the section are both there, or neither');
  if (!alone && (seen('.wl-sections__list').length !== 1 || seen('.wl-sections__one').length !== 1 || seen('.wl-sections__back').length)) wrong.push('the list and one section stand beside each other, with no way back');
  if (seen('.wl-sections__entry[aria-current]').length !== (alone ? 0 : 1)) wrong.push('the wrong number of marks');
  return [...wrong, ...underTitle()];
}
