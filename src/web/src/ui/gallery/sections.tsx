import { Children, type ReactNode } from 'react';
import { Sections } from '../shell/Sections.tsx';

/** The sections of Settings, for the scenes that show the page. pages/settings/settingsScene.test.ts holds them to it. */
export const SECTIONS = [
  [{ id: 'look', name: 'Look', icon: 'palette' }, { id: 'window', name: 'Window', icon: 'window' }, { id: 'notifications', name: 'Notifications', icon: 'bell' }],
  [{ id: 'accounts', name: 'Accounts', icon: 'user' }, { id: 'plugins', name: 'Plugins', icon: 'plug' }, { id: 'phone', name: 'Phone and tablet', icon: 'devices' }],
  [{ id: 'logbook', name: 'Logbook', icon: 'logbook' }, { id: 'waypoint', name: 'wayPoint', icon: 'waypoint' }],
];

/** What the list is called, and the way back to it. */
const LIST = { label: 'Sections', back: { name: 'Back to the list', press: 'set.sections', onPress: () => {} } };

/** Settings with one section shown. The children are the rows of the sections, in their order. */
export function SettingsSections({ at, open = true, children }: { at: string; open?: boolean; children: ReactNode }) {
  const rows = Children.toArray(children), ids = SECTIONS.flat().map((one) => one.id);
  return (
    <div className="wl-page-settings">
      <Sections {...LIST} value={at} open={open} press="set.section" onPick={() => {}}
        groups={SECTIONS.map((some) => some.map((one) => ({ ...one, rows: rows[ids.indexOf(one.id)] })))} />
    </div>
  );
}
