// The window of wayPoint, and the PC it runs on.
import type { SetupView, Snapshot } from '../state.ts';
import { setup } from '../wire/select.ts';
import { orUnread, pcRow, saidOnce, switchRow, type SettingRow, type Where } from './settings.ts';

const START = { key: 'window-startWithWindows', label: 'Start with Windows' }, ON_TOP = { key: 'window-onTop', label: 'Keep wayPoint on top' }, TRAY = { key: 'window-closeToTray', label: 'Close to the tray' }, AWAKE = { key: 'window-keepAwake', label: 'Keep the PC awake during a flight' };

/** How the ids of its presses begin. */
const OF = 'set.window';

export function windowRows(s: Snapshot, view: SetupView, where: Where): SettingRow[] {
  if (where === 'tablet') return saidOnce([pcRow(START.key, START.label), pcRow(ON_TOP.key, ON_TOP.label), pcRow(TRAY.key, TRAY.label), pcRow(AWAKE.key, AWAKE.label)]);
  const now = setup.window(view), mayPress = where === 'pc';
  return saidOnce(orUnread(s, [
    switchRow({ ...START, note: 'wayPoint starts in the tray when you sign in to Windows. Apps that start with wayPoint start then too.', on: now.startWithWindows ?? false, press: `${OF}.startWithWindows`, mayPress }),
    switchRow({ ...ON_TOP, on: now.onTop, press: `${OF}.onTop`, mayPress }),
    switchRow({ ...TRAY, note: 'On: closing the window keeps wayPoint running in the tray. Off: closing exits wayPoint, except while a flight or a job of wayPoint is under way.', on: now.closeToTray ?? true, press: `${OF}.closeToTray`, mayPress }),
    switchRow({ ...AWAKE, note: 'From Dispatch until 30 minutes after you park. The screen may still turn off.', on: now.keepAwake, press: `${OF}.keepAwake`, mayPress }),
  ]));
}
