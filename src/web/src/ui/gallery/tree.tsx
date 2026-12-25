import { createElement, type ReactNode } from 'react';

/** The markup of a page, kept as data (testing/aroundViews.ts), and what draws it. */
export type Tree = string | [tag: string, attributes: Record<string, string>, children: Tree[]];
const props: Record<string, string> = { 'xlink:href': 'xlinkHref', class: 'className', for: 'htmlFor', viewbox: 'viewBox', tabindex: 'tabIndex', maxlength: 'maxLength', readonly: 'readOnly', autocomplete: 'autoComplete', enterkeyhint: 'enterKeyHint', autocapitalize: 'autoCapitalize', spellcheck: 'spellCheck', value: 'defaultValue' };
export const draw = (tree: Tree, key: number): ReactNode => (typeof tree === 'string' ? tree
  : createElement(tree[0], { key, ...Object.fromEntries(Object.entries(tree[1]).map(([name, value]) => [props[name] ?? name, name === 'disabled' || name === 'readonly' ? true : name === 'tabindex' ? Number(value) : value])) }, ...tree[2].map(draw)));
export interface Shown {
  kind: string;
  title: string;
  icon?: string;
  second?: string;
  inside: Tree[];
  answers?: { text: string; press: string; icon?: string; main?: boolean; danger?: boolean; disabled?: boolean; leads?: boolean }[];
}
export const places = [{ id: 'fly', icon: 'flight', name: 'Fly' }, { id: 'flows', icon: 'flows', name: 'Flows' }, { id: 'logbook', icon: 'logbook', name: 'Logbook' }, { id: 'settings', icon: 'settings', name: 'Settings' }];
