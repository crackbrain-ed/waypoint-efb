import type { HomeEntry } from '../homePart.ts';
export default { id: 'passport', load: () => import('../Passport.tsx') } satisfies HomeEntry;
