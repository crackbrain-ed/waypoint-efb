// The form as the scenes of the gallery hold it.
import type { Insights } from '../state.ts';
import { source } from './dom.ts';

const form = await source('/src/stage/insights/form.ts') as typeof import('../stage/insights/form.ts');
export const drawnForm = (view: Insights) => ({ form: { title: form.words.title, ...form.formOf(view) } });
