// The Settings page. Its groups register themselves too, each with a file in groups/.
import type { PageEntry } from '../registry.ts';

export default { id: 'settings', shows: ['settings'], rail: 'settings', load: () => import('./SettingsPage.tsx') } satisfies PageEntry;
