// What is asked, said and written over every page.
import type { AroundEntry } from '../registry.ts';
export default { id: 'dialogs', load: () => import('./Dialogs.tsx') } satisfies AroundEntry;
