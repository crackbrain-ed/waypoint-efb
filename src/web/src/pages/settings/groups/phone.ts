import type { SettingsGroup } from '../group.ts';
import { Phone } from '../Phone.tsx';

export default { id: 'phone', name: 'Phone and tablet', icon: 'devices', draw: Phone } satisfies SettingsGroup;
