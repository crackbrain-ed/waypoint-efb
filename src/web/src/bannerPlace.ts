// Where today's lines over a page stand when a new part is above it: the page around gives the place. Undefined: at the head of today's own page.
import { createContext } from 'react';

export const BannerPlace = createContext<HTMLElement | null | undefined>(undefined);
