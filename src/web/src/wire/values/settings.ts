// The other groups of Settings: the window, the notifications, the phone, the backup, wayPoint itself.
import type { ValueRow } from '../rows.ts';

export const settings = {
  'set.rows': {
    shows: 'Every other setting', reads: ['setup.window', 'setup.notifications', 'pin.set', 'pin.lockAfter', 'phone.on', 'phone.address', 'reset.allowed', 'reset.reason', 'backup.on', 'backup.last', 'live.backupNotice', 'live.update'],
    shape: ['stage/setWindow.ts', 'stage/setNotify.ts', 'stage/setPhone.ts', 'stage/setBackup.ts', 'stage/setWaypoint.ts'], missing: { says: 'Not read, and why' }, pace: 'press',
  },
  'set.tablet': { shows: "How the app for the sim's tablet stands", reads: ['tablet.state', 'tablet.reason'], shape: ['stage/setTablet.ts'], missing: { says: 'Not read, and why' }, pace: 'press' },
} as const satisfies Record<string, ValueRow>;
