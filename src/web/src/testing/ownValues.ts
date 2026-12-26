// The values and words a scene of the gallery has of its own. A scene of a page draws the data the page's tests hold; what is written into the
// scene instead can say what no page says. Looked at is what is given to a part or drawn: the attributes, the fields of an object, a constant and plain text.
import { parseSync } from 'vite';
import { bare, inventory } from './copy.ts';

type Node = { type: string } & Record<string, unknown>;
const isNode = (x: unknown): x is Node => typeof x === 'object' && x !== null && typeof (x as Node).type === 'string';
/** How something is drawn or found, and not what it says. */
const LAYOUT = /^(?:className|style|size|sizes|kept|rel|href|key|id|press|wire|icon|kind|state|tone|tabIndex|viewBox|width|height|[xy][12]?|wordsX|length|digits|pitch|grounded|seconds|heading|data-.*|aria-(?:labelledby|controls|hidden|pressed|expanded|live))$/;
const known = new Set(inventory().flatMap((c) => c.entries.map((e) => bare(e.says))));

/** What a file has of its own, each as "name: value". A figure or a word is, unless it is a sentence of the copy inventory. The 0 a constant starts or falls back to is a count, and not one drawn. */
export function ownValues(path: string, source: string): string[] {
  const parsed = parseSync(path, source), out: string[] = [];
  if (parsed.errors.length) throw new Error(`${path}: ${parsed.errors[0].message}`);
  const say = (name: string, text: string) => {
    const said = text.trim().replace(/\s+/g, ' ');
    if (!known.has(bare(said)) && (/\d/.test(said) || (/\p{L}/u.test(said) && /^\p{Lu}|\s/u.test(said)))) out.push(`${name}: ${said}`);
  };
  /** The texts and figures a value can be, on either side of a choice. */
  const value = (name: string, n: unknown): void => {
    if (!isNode(n)) return;
    if (n.type === 'Literal' && ['string', 'number'].includes(typeof n.value)) say(name, String(n.value));
    else if (n.type === 'TemplateLiteral') say(name, (n.quasis as { value: { cooked: string } }[]).map((q) => q.value.cooked).join('{}'));
    else if (n.type === 'ConditionalExpression') { value(name, n.consequent); value(name, n.alternate); }
    else if (n.type === 'LogicalExpression') { value(name, n.left); value(name, n.right); }
    else if (n.type === 'JSXExpressionContainer' || n.type.startsWith('TS')) value(name, n.expression);
    else if (n.type === 'ArrayExpression') for (const e of n.elements as unknown[]) value(name, e);
  };
  const go = (x: unknown): void => {
    if (Array.isArray(x)) return x.forEach(go);
    if (!isNode(x) || x.type === 'ImportDeclaration' || /^TS(?:Type|Interface|Literal)/.test(x.type)) return;
    if (x.type === 'JSXText') return say('text', String(x.value));
    if (x.type === 'JSXElement' || x.type === 'JSXFragment') for (const child of x.children as unknown[]) value('text', child);
    if (x.type === 'JSXAttribute' || x.type === 'Property' || x.type === 'VariableDeclarator') {
      const key = (x.type === 'VariableDeclarator' ? x.id : x.type === 'Property' ? x.key : x.name) as Node, name = key.type === 'JSXNamespacedName' ? 'data-' : String(key.name ?? key.value ?? '');
      if (LAYOUT.test(name)) return;
      const before = out.length;
      value(name, x.type === 'VariableDeclarator' ? x.init : x.value);
      if (x.type === 'VariableDeclarator') out.push(...out.splice(before).filter((v) => v !== `${name}: 0`));
    }
    for (const [k, inner] of Object.entries(x)) if (k !== 'type') go(inner);
  };
  go(parsed.program);
  return out;
}
