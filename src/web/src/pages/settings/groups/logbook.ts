import type { SettingsGroup } from '../group.ts';
import { Backup } from '../Backup.tsx';

export default { id: 'logbook', name: 'Logbook', icon: 'logbook', draw: Backup } satisfies SettingsGroup;
