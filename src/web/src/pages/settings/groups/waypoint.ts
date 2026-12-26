import type { SettingsGroup } from '../group.ts';
import { Waypoint } from '../Waypoint.tsx';

export default { id: 'waypoint', name: 'wayPoint', icon: 'waypoint', draw: Waypoint } satisfies SettingsGroup;
