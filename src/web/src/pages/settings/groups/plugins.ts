import type { SettingsGroup } from '../group.ts';
import { Plugins } from '../Plugins.tsx';

export default { id: 'plugins', order: 50, draw: Plugins } satisfies SettingsGroup;
