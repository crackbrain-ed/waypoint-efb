// The form, the focus and what is next as the scenes of the gallery hold them.
import type { Insights } from '../state.ts';
import { source } from './dom.ts';

const form = await source('/src/stage/insights/form.ts') as typeof import('../stage/insights/form.ts');
const focus = await source('/src/stage/insights/focus.ts') as typeof import('../stage/insights/focus.ts');
export const drawnForm = (view: Insights) => ({
  form: { title: form.words.title, ...form.formOf(view) },
  focus: { title: focus.words.title, ...(view.coaching.open && { change: focus.words.change }), goals: focus.goalsSay(view.coaching) },
  next: { title: form.words.next, rows: form.nextOf(view) },
});
