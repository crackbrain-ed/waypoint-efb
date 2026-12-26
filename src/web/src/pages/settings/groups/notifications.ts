import type { SettingsGroup } from '../group.ts';
import { Notifications } from '../Notifications.tsx';

export default { id: 'notifications', name: 'Notifications', icon: 'bell', draw: Notifications } satisfies SettingsGroup;
