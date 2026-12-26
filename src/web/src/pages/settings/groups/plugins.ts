import type { SettingsGroup } from '../group.ts';
import { Plugins } from '../Plugins.tsx';

export default { id: 'plugins', name: 'Plugins', icon: 'plug', draw: Plugins } satisfies SettingsGroup;
