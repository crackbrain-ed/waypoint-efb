// The words of the pages, as a test sees them: every text of a source that a pilot may read, the copy inventory
// (design-system/line/copy) and what is wrong between the two. The rules are those of design-system/line/wording.md.
import { parseSync } from 'vite';
import { plain } from '../wire/names.ts';
import { EMOJI, FILLER, UNTOLD, wordFaults } from './banned.ts';
import { file, pageFiles, under, unionOf, withoutComments } from './wire.ts';

export type Files = [path: string, text: string][];
/** A text of a source. What is filled in is an empty pair of brackets: "to runway {}"; `as` has a name in them, for a new entry. */
export interface Said { text: string; line: number; as: string; button?: true }

interface Node { type: string; start: number; [key: string]: unknown }
const isNode = (x: unknown): x is Node => !!x && typeof (x as Node).type === 'string';

/** What stands under these names is read, however short it is: "kt", "passed". */
const READ = /^(label|text|second|sign|note|unit|tag|title|help|line|says|under|words|question|placeholder|alt|aria-(label|description|valuetext|placeholder|roledescription))$/;
/** Never read, as a key or an attribute: how a thing looks. */
const LOOKS = /^(class(Name)?|d|points|viewBox|preserveAspectRatio|transform|style)$/;
/** Nor these of an element: where it leads, what it is for the browser. */
const TECHNICAL = /^(id|key|href|src|rel|target|type|role|name|htmlFor|wire|press|icon|kind|aria-(labelledby|describedby|controls|owns|activedescendant))$/;
/** Calls that look for a text and show none. */
const LOOKS_FOR = /^(includes|startsWith|endsWith|indexOf|lastIndexOf|split|match|test|has|get|querySelector(All)?|closest|matches|(add|remove)EventListener|getAttribute|hasAttribute|normalize)$/;

/** Class names of ours and what is filled in, in any order. Between two names something is filled in, so there is one way to read it. */
const CLASSES = /^(?:\{\})*(?:-?wl-[\w-]*(?:\{\})+)*(?:-?wl-[\w-]*)?$/;

/** A text that is no id, class, address or question to the browser about its screen: words with a space between, a capital first, the end of a sentence, a picture, or praise in one word. */
export const isWords = (text: string): boolean => EMOJI.test(text) || (/^\p{L}+$/u.test(text) && FILLER.test(text)) || /\p{L}{2}/u.test(text)
  && !text.trim().split(/\s+/).every((part) => CLASSES.test(part))
  && !/^\([\w-]+: [\w-]+\)$/.test(text) && (/\S\s+\S|^\s|\s$/.test(text) || /^\P{L}*\p{Lu}/u.test(text) || /[.?!…:]$/.test(text));

/** The ids of the presses. A value has such an id too, and its label is no button. */
const PRESSES = new Set(pageFiles('wire/presses/').flatMap(([, text]) => [...text.matchAll(/^\s*'([\w.]+)':/gm)].map((m) => m[1])));
/** The words of an object that is a button: `{ press, label }`, or the control of a row. A row and a box have a label beside other things. */
function buttonLabel(n: Node): unknown {
  const of = new Map((n.properties as { key?: { name?: string }; value?: unknown }[]).map((p) => [p.key?.name, p.value]));
  if ((of.get('kind') as { value?: unknown } | undefined)?.value === 'button') return of.get('text');
  return of.has('press') && (of.get('press') as Node | undefined)?.type !== 'ObjectExpression' && !['key', 'id', 'wire', 'options', 'placeholder', 'control', 'value'].some((k) => of.has(k)) ? of.get('label') : undefined;
}

/** Every text of a source that may be read. Types, imports, what is compared and what is looked for are not. */
export function saidIn(path: string, source: string): Said[] {
  const json = path.endsWith('.json'), text = json ? `(${source}\n)` : source;
  const parsed = parseSync(json ? 'said.ts' : path, text);
  if (parsed.errors.length) throw new Error(`${path}: ${parsed.errors[0].message}`);
  const found: (Said & { at: number })[] = [], buttons: [from: number, to: number][] = [];
  const button = (n: unknown) => { if (isNode(n)) buttons.push([n.start, n.end as number]); };
  const add = (said: string, at: number, read: boolean, filled: unknown[] = []) => {
    const trim = (t: string) => t.trim().replace(/\s+/g, ' '), names = filled.map(nameOf);
    if ((read && /\p{L}/u.test(said.replaceAll('{}', ''))) || isWords(said)) found.push({ at, text: trim(said), line: text.slice(0, at).split('\n').length, as: trim(said.replace(/\{\}/g, () => `{${names.shift() ?? ''}}`)) });
  };
  /** The last name in what is filled in: "s.flight.callsign" is a callsign. The names of the jobs are not used for it. */
  const nameOf = (n: unknown): string => {
    const name = isNode(n) ? text.slice(n.start, n.end as number).replace(/'[^']*'|`[^`]*`/g, '').match(/[a-z]\w*(?!\w*\()/gi)?.at(-1) ?? 'value' : 'value';
    return Object.hasOwn(plain, name) ? `${name}Name` : name;
  };
  const literal = (n: unknown): n is Node & { value: string } => isNode(n) && n.type === 'Literal' && typeof n.value === 'string';
  const cooked = (n: Node) => (n.quasis as { value: { cooked: string } }[]).map((q) => q.value.cooked).join('{}');

  /** The parts of a sum of texts, in their order; null where no part is a text. */
  const sum = (n: Node): Node[] | null => {
    const parts = (x: Node): Node[] => (x.type === 'BinaryExpression' && x.operator === '+' ? [...parts(x.left as Node), ...parts(x.right as Node)] : [x]);
    const all = parts(n);
    return all.some((x) => literal(x) || x.type === 'TemplateLiteral') ? all : null;
  };
  const inner = (n: Node, read = false) => { for (const [key, value] of Object.entries(n)) if (key !== 'type') all(value, read); };
  const all = (x: unknown, read = false): void => { if (Array.isArray(x)) x.forEach((y) => all(y, read)); else if (isNode(x)) go(x, read); };
  /** A text that is only looked for says nothing, but what stands around it may. */
  const unlessText = (x: unknown) => { if (!literal(x)) all(x); };

  /** `read`: it stands where the pilot reads it. That goes on through a choice between two, and not into a call. */
  function go(n: Node, read: boolean): void {
    if (n.type === 'TSEnumDeclaration') return all(((n.body as Node | undefined)?.members ?? n.members) as unknown);
    if (n.type === 'TSEnumMember') return all(n.initializer);
    // Of a type only what is a value goes on: `x as T`, `x satisfies T`, `x!`.
    if (n.type.startsWith('TS')) return all(n.expression, read);
    switch (n.type) {
      case 'Literal': if (literal(n)) add(n.value, n.start, read); return;
      case 'TemplateLiteral': add(cooked(n), n.start, read, n.expressions as unknown[]); return all(n.expressions);
      case 'ImportDeclaration': case 'ExportAllDeclaration': case 'ImportExpression': return;
      case 'ExportNamedDeclaration': return all(n.declaration);
      case 'ConditionalExpression': all(n.test); all(n.consequent, read); return all(n.alternate, read);
      case 'LogicalExpression': all(n.left, read); return all(n.right, read);
      case 'ParenthesizedExpression': return all(n.expression, read);
      case 'ArrayExpression': return all(n.elements, read);
      case 'ObjectExpression': button(buttonLabel(n)); return inner(n);
      case 'SwitchCase': unlessText(n.test); return all(n.consequent);
      case 'BinaryExpression': {
        const parts = n.operator === '+' ? sum(n) : null;
        if (!parts) { unlessText(n.left); return unlessText(n.right); }
        add(parts.map((p) => (literal(p) ? p.value : p.type === 'TemplateLiteral' ? cooked(p) : '{}')).join(''), n.start, read, parts.flatMap((p) => (literal(p) ? [] : p.type === 'TemplateLiteral' ? p.expressions as unknown[] : [p])));
        return parts.forEach((p) => { if (p.type === 'TemplateLiteral') all(p.expressions); else unlessText(p); });
      }
      case 'MemberExpression': all(n.object); return n.computed ? unlessText(n.property) : undefined;
      case 'Property': case 'PropertyDefinition': {
        const key = n.key as Node, name = String(n.computed ? '' : key.name ?? key.value);
        if (n.computed) all(key);
        return LOOKS.test(name) ? undefined : all(n.value, READ.test(name));
      }
      case 'CallExpression': {
        const [id, label] = n.arguments as Node[];
        if (literal(id) && PRESSES.has(id.value)) button(label);
        const callee = n.callee as Node, name = String((callee.property as Node | undefined)?.name ?? '');
        if (!LOOKS_FOR.test(name)) { all(callee); return all(n.arguments); }
        // ['Enter', ' '].includes(key): the list is looked in, nobody reads it.
        const list = callee.object as Node;
        if (list.type === 'ArrayExpression') (list.elements as unknown[]).forEach(unlessText); else all(list);
        return (n.arguments as unknown[]).forEach(unlessText);
      }
      case 'JSXAttribute': {
        const name = n.name as { name: string | { name: string }; namespace?: { name: string } };
        const whole = name.namespace ? `${name.namespace.name}:${(name.name as { name: string }).name}` : name.name as string;
        return LOOKS.test(whole) || TECHNICAL.test(whole) ? undefined : all(n.value, READ.test(whole));
      }
      case 'JSXExpressionContainer': return all(n.expression, read);
      case 'JSXElement': case 'JSXFragment': {
        all((n.openingElement as Node | undefined)?.attributes);
        if ((n.openingElement as { name?: { name?: unknown } } | undefined)?.name?.name === 'Button') (n.children as Node[]).forEach(button);
        // What stands between two elements is one sentence, with its values in it.
        let run = '', from = n.start;
        const end = () => { add(run, from, true); run = ''; };
        for (const child of n.children as Node[]) {
          const held = child.expression as Node | undefined;
          if (run === '') from = child.start;
          if (child.type === 'JSXText') run += (child.value as string).replace(/\s*\n\s*/g, (gap, at: number, whole: string) => (at === 0 || at + gap.length === whole.length ? '' : ' '));
          else if (child.type === 'JSXExpressionContainer' && literal(held)) run += held.value;
          else if (child.type === 'JSXExpressionContainer') { if (held!.type !== 'JSXEmptyExpression') { run += '{}'; all(held, true); } } else { end(); go(child, false); }
        }
        return end();
      }
      default: return inner(n);
    }
  }
  all(parsed.program.body as unknown);
  return found.map(({ at, ...said }) => (buttons.some(([from, to]) => at >= from && at < to) ? { ...said, button: true } : said));
}

/** The texts of a source by the declaration they stand in, each once. */
export function saidBy(path: string, source: string): { at: string; says: string[] }[] {
  const said = saidIn(path, source), line = (at: number) => source.slice(0, at).split('\n').length;
  return (parseSync(path, source).program.body as unknown as Node[]).flatMap((n) => {
    const d = (n.declaration ?? n) as { id?: { name: string }; declarations?: { id: { name?: string } }[] }, from = line(n.start), to = line(n.end as number);
    const says = [...new Set(said.filter((s) => s.line >= from && s.line <= to).map((s) => s.text))];
    return says.length ? [{ at: d.id?.name ?? d.declarations?.[0].id.name ?? '', says }] : [];
  });
}

/** What a style sheet does to words: louder by capitals, or words of its own. */
const styleFaults = (css: string): string[] => [
  ...(/text-transform\s*:\s*(uppercase|capitalize)|small-caps/.test(css) ? ['capitals as style'] : []),
  ...[...css.matchAll(/\bcontent\s*:\s*(["'])(.*?)\1/g)].filter((m) => /\p{L}/u.test(m[2])).map((m) => `words in a style: "${m[2]}"`),
];
const codeFaults = (code: string): string[] => (/textTransform|fontVariant/.test(code) ? ['capitals as style'] : []);

export interface Entry { says: string; reads?: string; from?: string; why?: string; names?: string[] }
export interface Copy { folder: 'stage' | 'pages' | 'app'; name: string; entries: Entry[] }
const COPY = 'design-system/line/copy/';
export const copyFrom = (path: string, text: string): Copy => {
  const at = /(?:^|\/)(stage|pages|app)\/([^/]+)\.json$/.exec(path);
  if (!at) throw new Error(`${path}: a file of the inventory is stage/<stage>.json, pages/<page>.json or app/<source>.json`);
  return { folder: at[1] as Copy['folder'], name: at[2], entries: (JSON.parse(text) as (string | Entry)[]).map((e) => (typeof e === 'string' ? { says: e } : e)) };
};
/** "logbook.you" holds words of the Logbook too: a page that several tasks build has a file for each of its parts, and no two write in one. */
const partOf = (name: string): string => name.split('.')[0];
/** The copy inventory, file by file. */
export const inventory = (): Copy[] => under(COPY, /\.\w+$/).map((path) => copyFrom(path, file(path)));

/** What is filled in has a name in the inventory and none in the source. The jobs keep theirs: a product's name goes there. */
export const bare = (text: string): string => text.replace(/\{(\w*)\}/g, (whole, name: string) => (Object.hasOwn(plain, name) ? whole : '{}'));
export const jobIn = (text: string): boolean => bare(text).replaceAll('{}', '').includes('{');

const small = (name: string) => name[0].toLowerCase() + name.slice(1);
/** The part of the pages a source belongs to: "stage/cruise.ts" to cruise, "pages/flows/Row.tsx" to flows. */
const ownerOf = (path: string) => small(path.split('/')[1].replace(/\.\w+$/, ''));
export const stages = (): string[] => [...unionOf(file('src/web/src/state.ts'), 'StageId')!, ...unionOf(file('src/web/src/flightScreen.ts'), 'ScreenStage')!];

/** A source beside the pages, as brief.ts: its sentences are asked for by a page and stand in app/<source>.json. */
export const TECHNICAL_TEXT = /<\/?\w|:\/\/|^[A-Z]{3,6}$|\.exe$|^unknown wallpaper|^[a-z]+="/;
/** The names of products stand in these as they are, so what is a name is not looked at; the rest of the rules holds. */
const LOUD = ['an emoji', 'an exclamation mark', 'a long dash', UNTOLD];
const faultsOf = (folder: string, text: string, names?: string[]) => wordFaults(text, names).filter((fault) => folder !== 'app' || LOUD.includes(fault));

const plainWords = (text: string) => text.toLowerCase().match(/\p{L}{3,}/gu) ?? [];

/** What is wrong with the words of these sources, and between them and the inventory. `old` reads a file from outside the new folders. */
export function wrongWords(files: Files, copies: Copy[], old: (path: string) => string = (path) => file(`src/web/src/${path}`)): string[] {
  const out: string[] = [], known = stages();
  const said = files.filter(([path]) => !path.endsWith('.css')).map(([path, text]) => ({ path, folder: path.split('/')[0], owner: ownerOf(path), texts: saidIn(path, text).filter((t) => !path.startsWith('app/') || !TECHNICAL_TEXT.test(t.text)) }));
  for (const [path, text] of files) out.push(...(path.endsWith('.css') ? styleFaults(text) : codeFaults(text)).map((fault) => `${path}: ${fault}`));

  for (const { path, folder, owner, texts } of said) {
    // A source with the name of a stage or of a page has its sentences in that file or in the shared one. The parts all stages use have them with the stage that says them.
    const own = folder !== 'stage' || known.includes(owner);
    const listed = new Set(copies.filter((c) => c.folder === folder && (!own || partOf(c.name) === owner || c.name === 'shared')).flatMap((c) => c.entries.filter((e) => !e.from).map((e) => bare(e.says))));
    const names = (text: string) => copies.filter((c) => c.folder === folder).flatMap((c) => c.entries.filter((e) => bare(e.says) === bare(text)).flatMap((e) => e.names ?? []));
    for (const { text, line } of texts) {
      out.push(...faultsOf(folder, text, names(text)).map((fault) => `${path}:${line}: ${fault}: "${text}"`));
      if (!listed.has(bare(text))) out.push(`${path}:${line}: not in the copy inventory: "${text}"`);
    }
  }

  for (const { folder, name, entries } of copies) {
    const at = `copy/${folder}/${name}.json`, here = said.filter((s) => s.folder === folder);
    if (name !== 'shared' && !here.some((s) => s.owner === partOf(name)) && !(folder === 'stage' && known.includes(name))) out.push(`${at}: there is no such ${folder === 'stage' ? 'stage' : folder === 'pages' ? 'page' : 'source'}`);
    const speakers = folder !== 'stage' && name !== 'shared' ? here.filter((s) => s.owner === partOf(name)) : here;
    const says = new Set(speakers.flatMap((s) => s.texts.map((t) => bare(t.text))));
    const twice = entries.map((e) => bare(e.says)).filter((s, i, list) => list.indexOf(s) !== i);
    out.push(...twice.map((s) => `${at}: twice: "${s}"`));
    for (const e of entries) {
      out.push(...faultsOf(folder, e.says, e.names).map((fault) => `${at}: ${fault}: "${e.says}"`));
      out.push(...(e.names ?? []).filter((n) => !/\p{Lu}/u.test(n) || n === e.says || !e.says.includes(n)).map((n) => `${at}: "${n}" is no name in "${e.says}"`));
      if (!/\p{L}/u.test(e.says.replace(/\{\w*\}/g, '')) && !jobIn(e.says)) out.push(`${at}: it has no word of its own: "${e.says}"`);
      if (jobIn(e.says) !== (e.reads !== undefined)) out.push(`${at}: "reads" stands with a job, and only there: "${e.says}"`);
      if (!e.from) { if (!says.has(bare(e.says))) out.push(`${at}: nobody says it any more: "${e.says}"`); continue; }
      if (/^(ui|stage|pages)\//.test(e.from)) { out.push(`${at}: "from" is for the maps and for a source beside the pages: ${e.from}`); continue; }
      // The maps have the sentence whole: the name of a step, a short sign.
      if (e.from.startsWith('wire/')) { if (!saidIn(e.from, old(e.from)).some((t) => bare(t.text) === bare(e.says))) out.push(`${at}: ${e.from} doesn't say it any more: "${e.says}"`); continue; }
      const there = new Set(plainWords(withoutComments(old(e.from))));
      out.push(...plainWords(e.says.replace(/\{\w*\}/g, ' ')).filter((w) => !there.has(w)).map((w) => `${at}: ${e.from} doesn't say "${w}" any more: "${e.says}"`));
    }
  }
  return out;
}

/** The components have no words of their own: they get them from the page. The gallery's scenes are samples, no pilot reads them. */
export const componentWords = (files: Files): string[] => files.filter(([path]) => /^ui\/(?!gallery\/).*\.tsx?$/.test(path))
  .flatMap(([path, text]) => saidIn(path, text).map((s) => `${path}:${s.line}: a component has no words of its own: "${s.text}"`));

/** The sources beside the pages: what stands directly in src/. */
export const besidePages = (): Files => pageFiles('').filter(([path]) => /^\w+\.tsx?$/.test(path)).map(([path, text]) => [`app/${path}`, text]);
export const newSources = (): Files => [...['stage/', 'pages/'].flatMap(pageFiles), ...besidePages()];

/** The files of copy/app as they are to be: what is still said keeps its entry, what is new has the names of the source. */
export function appCopies(files: Files, copies: Copy[]): Map<string, (string | Entry)[]> {
  const out = new Map<string, (string | Entry)[]>();
  for (const [path, text] of files) {
    const kept = new Map(copies.find((c) => c.folder === 'app' && c.name === ownerOf(path))?.entries.map((e) => [bare(e.says), e])), list = new Map<string, string | Entry>();
    for (const said of saidIn(path, text)) {
      const key = bare(said.text), old = kept.get(key);
      if (list.has(key) || TECHNICAL_TEXT.test(said.text) || !/\p{L}/u.test(key.replace(/\{\w*\}/g, ''))) continue;
      list.set(key, !old ? (jobIn(said.text) ? { says: said.as, reads: '' } : said.as) : Object.keys(old).length > 1 ? old : old.says);
    }
    if (list.size) out.set(ownerOf(path), [...list.values()]);
  }
  return out;
}
