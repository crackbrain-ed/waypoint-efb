import { createContext } from 'react';
import type { SkyGroundProps } from '../shell/SkyGround.tsx';

/** The picture a whole scene stands over, whichever page it draws (scenes/behind.tsx). */
export const Over = createContext<Pick<SkyGroundProps, 'picture' | 'veil' | 'words' | 'limits' | 'tint'> | null>(null);
