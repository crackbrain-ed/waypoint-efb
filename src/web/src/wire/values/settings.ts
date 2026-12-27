// The other groups of Settings: the window, the notifications, the phone, the backup, wayPoint itself.
import type { ValueRow } from '../rows.ts';

export const settings = {
  'set.rows': {
    shows: 'Every other setting', reads: ['setup.window', 'setup.appVersions', 'setup.notifications', 'pin.set', 'pin.lockAfter', 'phone.on', 'phone.address', 'reset.allowed', 'reset.reason', 'backup.on', 'backup.last', 'live.backupNotice', 'live.update', 'tablet.state', 'tablet.reason', 'notify.sim', 'notify.windowsOff', 'notify.sent'],
    shape: ['stage/setWindow.ts', 'stage/setNotify.ts', 'stage/setPhone.ts', 'stage/setTablet.ts', 'stage/setBackup.ts', 'stage/setWaypoint.ts'], missing: { says: 'Not read, and why' }, pace: 'press',
  },
} as const satisfies Record<string, ValueRow>;
