// Every choice is seen before the press: no control steps to "the next one", and no button is named by the value it changes.
// A value is chosen by a Switch, a Choice, a SelectBox, a PictureChoice or a Slider. This reads every file of ui/ and pages/.
//
// Its limits: it reads one file at a time. It does not see a step that a function of another file makes under a plain name, an
// index that one press counts up and only the drawing looks up, or a value that has another name than those in CURRENT and is
// changed by a handler from outside. The review of a page looks for these.
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { parseSync } from 'vite';

const src = new URL('../', import.meta.url);
const FOLDERS = ['ui', 'pages'];

/** What finds the place of the current value in its list. */
const PLACE = /^(find(Last)?Index|(lastI|i)ndexOf)$/;
const STEP = /^(next|previous|prev|cycle|rotate|advance)([A-Z]\w*)?$/;
/** Names of what a control stands at. */
const CURRENT = /^(value|current|chosen|selected|picked)$/;
/** These say by themselves that a list opens, or that both ends or all options are seen. */
const SEEN = ['switch', 'radio', 'tab', 'option', 'radiogroup', 'tablist', 'listbox'];

/** The controls that show their options, and what is told by them may well be the other one: `<Switch onPress={() => setOn((v) => !v)} />`. */
const CHOOSERS = /^(Switch|Choice|SelectBox|PictureChoice|Slider|Tabs)$/;
const PRESS = /^on(Click|Press|Pick|KeyDown|KeyUp|PointerDown|PointerUp|MouseDown|MouseUp|TouchEnd)$/;

const bare = (n: any): any => (/^(TS(As|NonNull|Satisfies)Expression|ParenthesizedExpression|ChainExpression)$/.test(n?.type) ? bare(n.expression) : n);
const inside = (n: any): any[] => Object.values(n).flat().filter((c: any) => typeof c?.type === 'string');
const walk = (n: any, look: (n: any) => void): void => { look(n); inside(n).forEach((c) => walk(c, look)); };
const nameOf = (one: any): string => { const n = bare(one); return n?.type === 'MemberExpression' ? nameOf(n.property) : n?.type === 'CallExpression' ? nameOf(n.callee) : String(n?.name ?? n?.value ?? ''); };
const isStep = (one: any): boolean => { const n = bare(one); return n?.type === 'BinaryExpression' && /^[+-]$/.test(n.operator); };

/** Every offence in a file: "file:line what". */
function wrong(path: string, text: string): string[] {
  const { program, errors } = parseSync(path, text);
  assert.deepEqual(errors, [], path);
  const found = new Set<string>();
  const say = (n: any, what: string) => found.add(`${path}:${text.slice(0, n.start).split('\n').length} ${what}`);
  const code = (n: any) => text.slice(bare(n).start, bare(n).end);

  /** What the file calls by a name: its functions and its values. */
  const called = new Map<string, any[]>();
  const keep = (name: string, n: any) => { if (name && n) called.set(name, [...(called.get(name) ?? []), n]); };
  walk(program, (n) => {
    if (n.type === 'FunctionDeclaration') keep(n.id?.name, n.body);
    if (n.type === 'VariableDeclarator' && n.id.type === 'Identifier') keep(n.id.name, n.init);
  });
  /** A handler and everything of the file it uses. A part of the page that it draws is not followed: its own presses are looked at. */
  const reach = (from: any): any[] => {
    const all: any[] = [], seen = new Set<any>();
    const go = (n: any) => {
      if (seen.has(n)) return;
      seen.add(n);
      all.push(n);
      if (n.type === 'Identifier') called.get(n.name)?.forEach(go);
      for (const c of inside(n)) if (!(n.type === 'MemberExpression' && !n.computed && c === n.property) && !(n.type === 'Property' && !n.computed && c === n.key && c !== n.value)) go(c);
    };
    go(from);
    return all;
  };

  /** What a handler counts up or down before it looks something up; the count of a loop is none. */
  const counted = (all: any[]) => {
    const loops = new Set(all.filter((n) => n.type === 'ForStatement').map((n) => bare(n.update)));
    return new Set(all.flatMap((n) => {
      if (loops.has(n)) return [];
      if (n.type === 'UpdateExpression') return [code(n.argument)];
      if (n.type !== 'AssignmentExpression') return [];
      const right = bare(n.right);
      return /^[+-]=$/.test(n.operator) || (n.operator === '=' && right.type === 'BinaryExpression' && /^[+%-]$/.test(right.operator) && [right.left, right.right].some((s) => code(s) === code(n.left))) ? [code(n.left)] : [];
    }));
  };
  const handler = (from: any) => {
    const all = reach(from), moved = counted(all);
    const stepped = (n: any) => { let yes = false; walk(n, (p) => { if (p.type === 'UpdateExpression' || (/^(Identifier|MemberExpression)$/.test(p.type) && moved.has(code(p)))) yes = true; }); return yes; };
    for (const n of all) {
      if (n.type === 'MemberExpression' && n.computed && stepped(n.property)) say(n, `takes the one beside: ${code(n)}`);
      if (n.type === 'CallExpression' && nameOf(n.callee) === 'at' && n.arguments[0] && stepped(n.arguments[0])) say(n, `takes the one beside: ${code(n)}`);
      if (n.type === 'BinaryExpression' && n.operator === '%' && isStep(n.left)) say(n, `steps around a list: ${code(n)}`);
      if (isStep(n) && [n.left, n.right].some((s) => bare(s)?.type === 'CallExpression' && PLACE.test(nameOf(s)))) say(n, `steps on from the current one: ${code(n)}`);
      if (n.type === 'MemberExpression' && n.computed && isStep(n.property)) say(n, `takes the one beside: ${code(n)}`);
      if (n.type === 'CallExpression' && nameOf(n.callee) === 'at' && isStep(n.arguments[0])) say(n, `takes the one beside: ${code(n)}`);
      if (n.type === 'CallExpression' && STEP.test(nameOf(n.callee))) say(n, `takes the next: ${code(n)}`);
    }
  };

  /** The names a list gives to each of its things: `(o) =>` in `options.map((o) => ...)`, and the count of a loop. */
  const each = new Set<string>();
  walk(program, (n) => { if (n.type === 'CallExpression' && /^(map|flatMap)$/.test(nameOf(n.callee))) for (const a of n.arguments) for (const p of a.params ?? []) walk(p, (c) => { if (c.type === 'Identifier') each.add(c.name); }); if (n.type === 'ForStatement') for (const d of n.init?.declarations ?? []) each.add(nameOf(d.id)); });
  const rootOf = (one: any): string => { const n = bare(one); return n.type === 'MemberExpression' ? rootOf(n.object) : String(n.name ?? ''); };
  /** A press that turns to the other value, or to the one a table gives for the current one. `shown` is what aria-expanded tells: opening and closing that is no choice. */
  const other = (from: any, shown: Set<string>) => {
    for (const n of reach(from)) {
      if (n.type !== 'CallExpression') continue;
      const setter = nameOf(n.callee).replace(/^set(?=[A-Z])/, ''), sets = setter[0]?.toLowerCase() + setter.slice(1);
      for (const a of n.arguments.map(bare)) {
        const turned = a.type === 'ArrowFunctionExpression' && a.expression ? bare(a.body) : a;
        if (turned.type === 'UnaryExpression' && turned.operator === '!' && !shown.has(code(turned.argument)) && !shown.has(sets)) say(n, `turns to the other one: ${code(n)}`);
        if (turned.type === 'ConditionalExpression' && /^[!=]==?$/.test(bare(turned.test).operator ?? '') && [turned.consequent, turned.alternate].every((b) => bare(b).type === 'Literal')) say(n, `turns to the other one: ${code(n)}`);
        if (turned.type === 'MemberExpression' && turned.computed && /^(Identifier|MemberExpression)$/.test(bare(turned.property).type) && !each.has(rootOf(turned.property))) say(n, `takes what follows the current one: ${code(n)}`);
      }
    }
  };

  walk(program, (n) => {
    const opening = n.type === 'JSXElement' ? n.openingElement : null;
    if (!opening) return;
    const attributes = new Map<string, any>(opening.attributes.filter((a: any) => a.type === 'JSXAttribute').map((a: any) => [String(a.name.name), a.value?.type === 'JSXExpressionContainer' ? a.value.expression : a.value]));
    const handlers = [...attributes].filter(([name, value]) => /^on[A-Z]/.test(name) && value).map(([, value]) => value);
    handlers.forEach(handler);

    const tag = code(opening.name), role = nameOf(attributes.get('role'));
    const presses = [...attributes].filter(([name, value]) => PRESS.test(name) && value).map(([, value]) => value);
    if (!(tag === 'button' || /Button$/.test(tag) || role === 'button' || presses.length) || attributes.has('aria-haspopup') || SEEN.includes(role) || CHOOSERS.test(tag)) return;
    const shown = new Set<string>();
    if (attributes.get('aria-expanded')) walk(attributes.get('aria-expanded'), (p) => { if (/^(Identifier|MemberExpression)$/.test(p.type)) shown.add(code(p)); });
    presses.forEach((one) => other(one, shown));
    // Its name: the words between its ends, also inside plain elements, and its label.
    const names: any[] = [];
    const word = (one: any): void => {
      const c = bare(one);
      if (c.type === 'JSXExpressionContainer') word(c.expression);
      else if (c.type === 'JSXFragment' || c.type === 'JSXElement') { if (c === n || !c.openingElement || /^[a-z]/.test(code(c.openingElement.name))) c.children.forEach(word); }
      // What only decides whether a sign or a ring is drawn is no word.
      else if (c.type === 'LogicalExpression' && c.operator === '&&') word(c.right);
      else if (c.type === 'ConditionalExpression' && [c.consequent, c.alternate].some((b) => /^JSX/.test(bare(b).type))) [c.consequent, c.alternate].forEach(word);
      else names.push(c);
    };
    word(n);
    for (const label of ['aria-label', 'children', 'label']) if (attributes.has(label)) names.push(bare(attributes.get(label)));
    /** What a press decides by: "mode" in `mode === 'a' ? 'b' : 'a'`, in `NEXT[mode]` and in `pick(!mode)`. */
    const by = new Set<string>();
    for (const one of handlers.flatMap(reach)) {
      if (one.type === 'ConditionalExpression') walk(one.test, (t) => { if (/^(Identifier|MemberExpression)$/.test(t.type)) by.add(code(t)); });
      if (one.type === 'MemberExpression' && one.computed) by.add(code(one.property));
      if (one.type === 'CallExpression') for (const a of one.arguments.map(bare)) if (a.type === 'UnaryExpression' && a.operator === '!') by.add(code(a.argument));
    }
    for (const name of names) {
      // `value`, `NAMES[value]`, `nameOf(value)`, `${value}`, `value === 'a' ? 'A' : 'B'`.
      const parts: any[] = [];
      walk(name, (p) => { if (/^(Identifier|MemberExpression)$/.test(p.type)) parts.push(p); });
      const told = parts.find((p) => CURRENT.test(nameOf(p)) || (by.has(code(p)) && !shown.has(code(p))));
      if (told) say(n, `a button named by its value: ${code(told)}`);
    }
  });
  return [...found];
}

test('risk 4: no control of the new pages steps through its values or is named by one', () => {
  const files = FOLDERS.filter((d) => existsSync(new URL(d, src))).flatMap((d) => (readdirSync(new URL(d, src), { recursive: true }) as string[]).map((f) => `${d}/${f.replaceAll('\\', '/')}`))
    .filter((f) => /\.[jt]sx?$/.test(f) && !/\.test\./.test(f));
  assert.ok(files.includes('ui/form/Choice.tsx') && files.includes('ui/lib/arrows.ts'), 'the files are read');
  assert.deepEqual(files.flatMap((f) => wrong(f, readFileSync(new URL(f, src), 'utf8'))), []);
});

test('risk 4: each way to step or to hide the choice is found, with its file and line', () => {
  for (const [bad, what] of [
    ['<Button onPress={() => pick(LIST[(i + 1) % LIST.length])}>Network</Button>', 'steps around a list'],
    ['<button onClick={() => pick(LIST[LIST.indexOf(value) + 1])}>Network</button>', 'steps on from the current one'],
    ['<button onClick={() => pick(LIST[LIST.findIndex((o) => o.id === at) - 1])}>Network</button>', 'steps on from the current one'],
    ['<button onClick={() => { const i = LIST.indexOf(at); pick(LIST[i + 1] ?? LIST[0]); }}>Network</button>', 'takes the one beside'],
    ['<button onClick={() => pick(LIST.at(i - 1))}>Network</button>', 'takes the one beside'],
    ['<button onClick={() => pick(next(at))}>Network</button>', 'takes the next'],
    ['<Row onPress={() => pick(themes.nextOf(at))} />', 'takes the next'],
    ['<button onClick={() => pick(at)}>{value}</button>', 'a button named by its value'],
    ['<button onClick={open}><b>{NAMES[value]}</b></button>', 'a button named by its value'],
    ['<Button onPress={open}>{props.value}</Button>', 'a button named by its value'],
    ['<button aria-label={`Network ${chosen}`} onClick={open} />', 'a button named by its value'],
    ["<Button onPress={() => pick(mode === 'brief' ? 'metar' : 'brief')}>{mode}</Button>", 'a button named by its value'],
    ['<Button onPress={() => pick(AFTER[mode])}>{WORDS[mode]}</Button>', 'a button named by its value'],
    ["<Button onPress={() => pick(!still)}>{still ? 'Less' : 'Full'}</Button>", 'a button named by its value'],
    ['<div role="button" onClick={open}>{selected}</div>', 'a button named by its value'],
    ['<Chip onPress={open}>{value}</Chip>', 'a button named by its value'],
    ['<a href="#" onClick={open}>{value}</a>', 'a button named by its value'],
    ["<Button onPress={() => pick(value === 'a' ? 'b' : 'a')}>Network</Button>", 'turns to the other one'],
    ['<button onClick={() => setOn((v) => !v)}>Network</button>', 'turns to the other one'],
    ['<button onClick={() => setOn(!on)}>Network</button>', 'turns to the other one'],
    ['<button aria-expanded={open} onClick={() => setOn((v) => !v)}>Network</button>', 'turns to the other one'],
    ['<button onClick={() => pick(AFTER[at])}>Network</button>', 'takes what follows the current one'],
    ['<button onClick={() => { i += 1; pick(LIST[i]); }}>Network</button>', 'takes the one beside'],
    ['<button onClick={() => { i++; pick(LIST[i]); }}>Network</button>', 'takes the one beside'],
    ['<button onClick={() => { i = i + 1; pick(LIST.at(i)); }}>Network</button>', 'takes the one beside'],
    ['<button onClick={() => pick(LIST[++i % 3])}>Network</button>', 'takes the one beside'],
  ]) {
    const found = wrong('ui/form/Sample.tsx', `// A sample.\nexport const x =\n  ${bad};\n`);
    assert.ok(found.some((f) => f.startsWith(`ui/form/Sample.tsx:3 ${what}: `)), `${bad}\n${found.join('\n')}`);
  }
  // Through a function of the file, declared or kept under a name.
  for (const step of ['function step() { pick((i + 1) % 3); }', 'const step = () => pick((i + 1) % 3);', 'const go = () => pick((i + 1) % 3), step = () => { go(); };']) {
    assert.equal(wrong('ui/form/Sample.tsx', `${step}\nexport const x = <button onClick={step}>Network</button>;`).length, 1, step);
  }
});

test('what shows its options may have its value as a name, and what draws may count', () => {
  for (const good of [
    '<button aria-haspopup="listbox" onClick={open}>{value}</button>', '<button role="switch" onClick={() => press(!on)}>{value}</button>',
    '<button role="radio" onClick={() => pick(o.id)}>{o.text}</button>', '<Button onPress={() => pick(o.id)}>{o.text}</Button>', '<Button onPress={() => { if (!busy) go(); }}>{text}</Button>',
    '<Button onPress={() => { if (!busy) go(); }}>{busy ? words.saving : words.save}</Button>', '<button onClick={() => { if (!busy) go(); }}>{busy ? <Ring /> : <Icon name="plus" />}{text}</button>',
    '<button aria-expanded={open} onClick={() => setOpen((v) => !v)}>More</button>', '<button aria-expanded={open} onClick={() => onOpen(!open)}>{open ? words.less : words.more}</button>',
    '<Switch on={on} onPress={() => setOn((v) => !v)} />', '<>{options.map((o) => <button onClick={() => go(PAGES[o.id])}>{o.text}</button>)}</>', '<button onClick={() => { for (let i = 0; i < 3; i++) send(LIST[i]); }}>Send</button>',
    '<p>{value}</p>', '<path d={points.map((p, i) => line(p, points[(i + 1) % points.length]))} />', '<button onClick={() => go(at.length + 1)}>More</button>',
  ]) assert.deepEqual(wrong('ui/form/Sample.tsx', `export const x = ${good};`), [], good);
});
