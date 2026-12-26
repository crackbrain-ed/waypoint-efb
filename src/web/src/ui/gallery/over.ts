import { createContext } from 'react';
import type { SkyGroundProps } from '../shell/SkyGround.tsx';

/** What a whole scene stands over, whichever page it draws: a picture (scenes/behind.tsx) or another sky (skies.tsx). */
export const Over = createContext<Pick<SkyGroundProps, 'colors' | 'ground' | 'picture' | 'veil' | 'words' | 'limits' | 'tint'> | null>(null);
