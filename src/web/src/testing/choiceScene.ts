// The words of what is chosen over an answer and of its groups, for the scenes that draw them.
import type { Asked, Insights, QuestionId } from '../state.ts';
import { source } from './dom.ts';

const { ofSay, rangesOf, splitsOf, standsSay, typeSay, typesOf, words } = await source('/src/stage/insights/choice.ts') as typeof import('../stage/insights/choice.ts');
const { splitDrawn, words: split } = await source('/src/stage/insights/split.ts') as typeof import('../stage/insights/split.ts');
const { list: { count: _, ...rest } } = await source('/src/stage/insights/set.ts') as typeof import('../stage/insights/set.ts');
export const list = rest;

/** The type over the questions about your flying: with one type there is none to choose. */
export function drawnType(view: Insights) {
  const options = typesOf(view), { type } = view.answers;
  return options.length && type !== null ? { pick: { label: words.flying, value: type, options }, list, of: standsSay(typeSay(view, type), 'told') } : undefined;
}
export function drawnChoice(id: QuestionId, asked: Asked, view: Insights) {
  const types = typesOf(view), { few, rows, ...drawn } = splitDrawn(id as 'landing', asked, view)!;
  return {
    choices: { type: types.length ? { label: words.type, value: asked.type, options: types } : null, range: { label: words.range, value: asked.range, options: rangesOf(asked) }, of: standsSay(ofSay(asked, view), 'told') },
    split: { title: split.title, by: { label: words.split, value: asked.split!.by, options: splitsOf(asked) }, ...drawn, rows: few ? rows.filter((r) => few.ids.includes(r.id)) : rows, more: few && few.all },
  };
}
