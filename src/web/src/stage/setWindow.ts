// The window of wayPoint, and the PC it runs on.
import type { SetupView, Snapshot } from '../state.ts';
import { setup } from '../wire/select.ts';
import { orUnread, pcRow, switchRow, type SettingRow, type Where } from './settings.ts';

const ON_TOP = { key: 'window-onTop', label: 'Keep wayPoint on top' }, AWAKE = { key: 'window-keepAwake', label: 'Keep the PC awake during a flight' };

/** How the ids of its presses begin. */
const OF = 'set.window';

export function windowRows(s: Snapshot, view: SetupView, where: Where): SettingRow[] {
  if (where === 'tablet') return [pcRow(ON_TOP.key, ON_TOP.label), pcRow(AWAKE.key, AWAKE.label)];
  const now = setup.window(view), mayPress = where === 'pc';
  return orUnread(s, [
    switchRow({ ...ON_TOP, on: now.onTop, press: `${OF}.onTop`, mayPress }),
    switchRow({ ...AWAKE, note: 'From Dispatch until 30 minutes after you park. The screen may still turn off.', on: now.keepAwake, press: `${OF}.keepAwake`, mayPress }),
  ]);
}
