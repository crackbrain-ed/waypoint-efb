// The map of the values: what stands on the pages, where each comes from, and what stands there when it can't be read.
import type { ValueRow } from '../rows.ts';
import { always } from './always.ts';
import { atc } from './atc.ts';
import { before } from './before.ts';
import { debrief } from './debrief.ts';
import { dispatch } from './dispatch.ts';
import { flying } from './flying.ts';
import { logbook } from './logbook.ts';
import { pages } from './pages.ts';
import { plugins } from './plugins.ts';
import { weather } from './weather.ts';

export const values = { ...always, ...before, ...dispatch, ...flying, ...atc, ...debrief, ...weather, ...logbook, ...pages, ...plugins } as const;
export type ValueId = keyof typeof values;
export const valueRow = (id: ValueId): ValueRow => values[id];
