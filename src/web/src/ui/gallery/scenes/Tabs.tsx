import { useState } from 'react';
import { tabId, Tabs } from '../../form/Tabs.tsx';

const TABS = ['Insights', 'Approach', 'You', 'Aircraft', 'Airports', 'Evenings', 'Flights'].map((text) => ({ id: text, text }));

export const views = ['first', 'last', 'focus'];
export const keys = { focus: ['Tab', 'ArrowRight'] };

export default function Scene({ view }: { view?: string }) {
  const [value, setValue] = useState(view === 'last' ? 'Flights' : 'Insights');
  return <div style={{ padding: 18 }}><Tabs tabs={TABS} value={value} label="Logbook" panel="part" press="example" onPick={setValue} /><p id="part" role="tabpanel" aria-labelledby={tabId('part', value)}>{`This is ${value}.`}</p></div>;
}

/** The open one is in view. */
export function check(): string[] {
  const row = document.querySelector('.wl-tabs')!.getBoundingClientRect(), open = document.querySelector('[aria-selected="true"]')!.getBoundingClientRect();
  return open.left < row.left - 1 || open.right > row.right + 1 ? ['the open tab is not in view'] : [];
}
