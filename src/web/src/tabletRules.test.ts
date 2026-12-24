// What the tablet's build does not see in the new pages' script: something that shows only under a mouse, and a date or a
// number made into words outside of the one file for it. The rules are design-system/line/tablet-rules.json.
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { parseSync } from 'vite';

const src = new URL('./', import.meta.url);
const sentences = new Map((JSON.parse(readFileSync(new URL('../../../design-system/line/tablet-rules.json', src), 'utf8')).rules as { id: string; rule: string }[]).map((r) => [r.id, r.rule]));
/** The new pages. Today's pages are not looked at: they go when the new ones are finished. */
const FOLDERS = ['ui', 'pages', 'stage', 'wire'];
/** The one file that makes words of dates, times and numbers. */
const FORMAT = 'wire/format.ts';

const HOVER = /^(mouse(enter|over|move)|pointer(enter|over))$/, PRESS = /^(click|focus(in)?|(mouse|pointer|key)(down|up)|touch(start|end)|change|input)$/;
/** `onMouseEnterCapture` as `mouseenter`. */
const eventOf = (name: string) => (/^on[A-Z]/.test(name) ? name.slice(2).replace(/Capture$/, '').toLowerCase() : '');
const nameOf = (key: any): string => (key?.type === 'Literal' ? String(key.value) : key?.type === 'TemplateLiteral' && !key.expressions.length ? key.quasis[0].value.cooked : key?.name ?? '');
const keysOf = (object: any): string[] => (object?.type === 'ObjectExpression' ? object.properties.map((p: any) => nameOf(p.key)) : []);

/** Every offence in a file: "file:line, the rule, its sentence: what it found". */
function wrong(path: string, text: string): string[] {
  const { program, errors } = parseSync(path, text);
  assert.deepEqual(errors, [], path);
  const found: [at: number, id: string, what: string][] = [], heard: { on: string; event: string; at: number }[] = [];
  const code = (n: any) => text.slice(n.start, n.end);
  /** A property set on something the script holds: its title, or a handler as `onmouseenter`. */
  const set = (at: number, on: string, name: string) => {
    if (name === 'title' && !/(^|\.)document$/.test(on)) found.push([at, 'TR4', 'title set by script']);
    if (/^on[a-z]+$/.test(name)) heard.push({ on, event: name.slice(2), at });
  };
  /** The names an element is given, by an attribute or a written-out object. */
  const element = (at: number, tag: string, names: string[]) => {
    if (/^[a-z]/.test(tag) && names.includes('title')) found.push([at, 'TR4', `title on <${tag}>`]);
    const events = names.map(eventOf), hover = events.find((e) => HOVER.test(e));
    if (hover && !events.some((e) => PRESS.test(e))) found.push([at, 'TR4', `${hover} without a press or the focus on <${tag}>`]);
  };
  const look = (n: any) => {
    if (n.type === 'JSXOpeningElement') element(n.start, text.slice(n.name.start, n.name.end), n.attributes.flatMap((a: any) => (a.type === 'JSXSpreadAttribute' ? keysOf(a.argument) : [nameOf(a.name)])));
    if (n.type === 'CallExpression') {
      const called = nameOf(n.callee.property ?? n.callee), [first, second] = n.arguments;
      if (called === 'createElement') element(n.start, /Literal$/.test(first?.type) && nameOf(first) || 'Part', keysOf(second));
      if (called === 'setAttribute' && first?.type !== 'Identifier' && n.callee.object) set(n.start, code(n.callee.object), nameOf(first));
      if (called === 'assign' && first && first.type !== 'ObjectExpression') for (const from of n.arguments.slice(1)) for (const name of keysOf(from)) set(n.start, code(first), name);
      if (called === 'addEventListener' && /Literal$/.test(first?.type)) heard.push({ on: n.callee.object ? code(n.callee.object) : 'window', event: nameOf(first), at: n.start });
    }
    if (n.type === 'AssignmentExpression' && n.left.type === 'MemberExpression' && (!n.left.computed || n.left.property.type !== 'Identifier')) set(n.start, code(n.left.object), nameOf(n.left.property));
    if (path !== FORMAT) {
      const name = n.type === 'Identifier' ? n.name : n.type === 'Literal' && typeof n.value === 'string' ? n.value : n.type === 'TemplateElement' ? n.value.cooked : '';
      if (/^(Intl|toLocale\w*)$/.test(name)) found.push([n.start, 'TR10', name]);
    }
    for (const child of Object.values(n).flat() as any[]) if (typeof child?.type === 'string') look(child);
  };
  look(program);
  for (const { on, event, at } of heard) if (HOVER.test(event) && !heard.some((h) => h.on === on && PRESS.test(h.event))) found.push([at, 'TR4', `${event} without a press or the focus on ${on}`]);
  return found.sort((a, b) => a[0] - b[0]).map(([at, id, what]) => `${path}:${text.slice(0, at).split('\n').length} ${id} ${sentences.get(id)}: ${what}`);
}

test('the new pages keep the tablet\'s rules', () => {
  const files = FOLDERS.filter((d) => existsSync(new URL(d, src))).flatMap((d) => (readdirSync(new URL(d, src), { recursive: true }) as string[]).map((f) => `${d}/${f.replaceAll('\\', '/')}`))
    .filter((f) => /\.[jt]sx?$/.test(f) && !/\.test\./.test(f));
  assert.deepEqual(files.flatMap((f) => wrong(f, readFileSync(new URL(f, src), 'utf8'))), []);
});

test('each rule finds what breaks it, names the file, the line and the rule, and lets the repaired script pass', () => {
  const samples: [id: string, bad: string, good: string][] = [
    ['TR4', '<p title="Wind">12</p>', '<p aria-label="Wind">12</p>'],
    ['TR4', '<p {...{ title: "Wind" }}>12</p>', '<p {...{ id: "Wind" }}>12</p>'],
    ['TR4', 'createElement("p", { title: "Wind" })', 'createElement("p", { id: "Wind" })'],
    ['TR4', 'mark.setAttribute("title", "Wind")', 'mark.setAttribute("aria-label", "Wind")'],
    ['TR4', 'mark.title = "Wind"', 'document.title = "wayPoint"'],
    ['TR4', 'mark.setAttribute(`title`, "Wind")', 'mark.setAttribute(`aria-label`, "Wind")'],
    ['TR4', 'Object.assign(mark, { title })', 'Object.assign({}, { title })'],
    ['TR4', 'mark.onmouseenter = open', '[mark.onmouseenter = open, mark.onclick = open]'],
    ['TR4', 'Object.assign(mark, { onmouseover: open })', 'Object.assign(mark, { onmouseover: open, onfocus: open })'],
    ['TR4', 'mark.addEventListener(`mouseenter`, open)', 'mark.addEventListener(`click`, open)'],
    ['TR4', '<p onMouseEnter={open} />', '<p onMouseEnter={open} onClick={open} />'],
    ['TR4', '<Row onPointerOverCapture={open} onMouseLeave={shut} />', '<Row onPointerOverCapture={open} onFocus={open} />'],
    ['TR4', 'mark.addEventListener("mouseenter", open)', '[mark.addEventListener("mouseenter", open), mark.addEventListener("focus", open)]'],
    ['TR10', 'new Intl.NumberFormat("en")', 'formatNumber(5)'],
    ['TR10', 'globalThis.Intl', 'globalThis.name'],
    ['TR10', 'day.toLocaleDateString()', 'formatDay(day)'],
    ['TR10', 'day[`toLocaleString`]()', 'day[`toString`]()'],
    ['TR10', 'day["toLocaleString"]()', 'day["toString"]()'],
  ];
  for (const [id, bad, good] of samples) {
    const found = wrong('ui/Sample.tsx', `// A sample.\nexport const x =\n  ${bad};\n`);
    assert.equal(found.length, 1, `${bad}\n${found.join('\n')}`);
    assert.ok(found[0].startsWith(`ui/Sample.tsx:3 ${id} ${sentences.get(id)}: `), found[0]);
    assert.deepEqual(wrong('ui/Sample.tsx', `export const x =\n  ${good};\n`), [], good);
  }
  // A part of the page may have a title: what it draws with it is looked at in the part's own file.
  assert.deepEqual(wrong('pages/Fly.tsx', 'export const x = <Dialog title="Leave the flight?" />;'), []);
  // The one file for words may use them, a file beside it may not; a comment is no use.
  const words = 'export const day = (d: Date) => d.toLocaleDateString("en"); // Intl';
  assert.deepEqual(wrong(FORMAT, words), []);
  assert.equal(wrong('wire/zone.ts', words).length, 1);
});

test('a text that looks like code is only a text', () => {
  const code = '${globalThis.ranHere = 1}', was = sentences.get('TR4')!;
  sentences.set('TR4', code);
  try { assert.ok(wrong('ui/Sample.tsx', `export const x = <p title="${code}" />;`)[0].includes(`TR4 ${code}: `)); } finally { sentences.set('TR4', was); }
  assert.ok(!('ranHere' in globalThis));
});
