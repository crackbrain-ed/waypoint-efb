// The design system Line (design-system/line) keeps its own rules, shares no name with the styles of today's pages,
// and its tools run with what is in the repository.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { appendFileSync, cpSync, existsSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { isBuiltin } from 'node:module';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { after, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import postcss from 'postcss';

const design = fileURLToPath(new URL('../../../design-system/', import.meta.url)), line = join(design, 'line');
const read = (path: string) => readFileSync(join(line, path), 'utf8');
const css = (folder: string) => (readdirSync(folder, { recursive: true }) as string[]).filter((f) => f.endsWith('.css')).map((f) => f.replaceAll('\\', '/')).sort();

const temp = mkdtempSync(join(tmpdir(), 'wp-line-'));
after(() => rmSync(temp, { recursive: true, force: true }));
let copies = 0;
/** Line with the app icons beside it, to plant an offence into. */
const copy = () => {
  const to = join(temp, String(++copies));
  cpSync(line, join(to, 'line'), { recursive: true });
  cpSync(join(design, 'app-icons'), join(to, 'app-icons'), { recursive: true });
  return join(to, 'line');
};
const run = (folder: string, tool: string, ...args: string[]) => {
  const r = spawnSync(process.execPath, [join(folder, 'tools', tool), ...args], { encoding: 'utf8' });
  return { ok: r.status === 0, said: r.stdout + r.stderr };
};
/** A tool that must end with an error, and what it says. */
const refused = (folder: string, tool: string) => {
  const { ok, said } = run(folder, tool);
  assert.equal(ok, false, said);
  return said;
};
const change = (file: string, was: string, now: string) => {
  const text = readFileSync(file, 'utf8');
  assert.equal(text.split(was).length, 2, `${was} stands once in ${file}`);
  writeFileSync(file, text.replace(was, () => now));
};

test('the guard, the colours, the words and the icons: each tool runs in the repository without an error', (t) => {
  for (const [tool, ...args] of [['check-line.mjs'], ['check-tokens.mjs'], ['descriptions.mjs', '--check'], ['icons.mjs', '--check']]) {
    const { ok, said } = run(line, tool, ...args);
    assert.ok(ok, `${tool}\n${said}`);
    t.diagnostic(`${tool}: ${said.trim()}`);
  }
});

test('the guard fails on an offence in a real file, on one it no longer catches, and over the size limit', () => {
  const offence = copy();
  appendFileSync(join(offence, 'components/button.css'), '@layer wl-components { .wl-button { color: #fff; } }\n');
  assert.match(refused(offence, 'check-line.mjs'), /components\/button\.css: raw colour #fff/);

  const blind = copy();
  change(join(blind, 'tools/rules.mjs'), 'say("TR1 subgrid")', '0');
  assert.match(refused(blind, 'check-line.mjs'), /the guard misses: .*subgrid/);

  const forgotten = copy();
  writeFileSync(join(forgotten, 'pages/planted.css'), '@layer wl-pages {}\n');
  assert.match(refused(forgotten, 'check-line.mjs'), /line\.css: pages\/planted\.css is not imported/);

  const large = copy(), limit = JSON.parse(read('theme-rules.json')).maxStyleKB;
  assert.equal(limit, 160);
  appendFileSync(join(large, 'components/button.css'), `/* ${'x'.repeat(limit * 1024)} */\n`);
  assert.match(refused(large, 'check-line.mjs'), /the style files are larger than 160 KB/);
});

test('the colour check fails on a caution too faint to read, on two states that look alike, and on violet', () => {
  const caution = '--wl-color-caution: #f0b45a;', ok = '--wl-color-ok: #7fd99a;', accent = '--wl-color-accent: #8ccbff;';
  for (const [was, now, words] of [
    [caution, '--wl-color-caution: #5a4320;', /dark: caution on ground/],
    [ok, '--wl-color-ok: #f0b45a;', /dark: ok and caution look alike/],
    [accent, '--wl-color-accent: #c9a0ff;', /dark: --wl-color-accent is purple/],
  ] as const) {
    const folder = copy();
    change(join(folder, 'tokens.css'), was, now);
    assert.match(refused(folder, 'check-tokens.mjs'), words);
  }
});

/** The names a style file gives: classes, keyframes, layers and custom properties. */
function names(text: string) {
  const out = new Set<string>();
  const root = postcss.parse(text);
  root.walkRules((rule) => {
    for (const [, name] of rule.selector.replace(/\[[^\]]*\]/g, '').matchAll(/\.(-?[a-z_][\w-]*)/gi)) out.add(`.${name}`);
  });
  root.walkAtRules(/keyframes$/, (rule) => { out.add(`@keyframes ${rule.params}`); });
  root.walkAtRules('layer', (rule) => { for (const name of rule.params.split(',')) if (name.trim()) out.add(`@layer ${name.trim()}`); });
  root.walkDecls(/^--/, (decl) => { out.add(decl.prop); });
  return out;
}

/** What of a file of Line could reach a page that is not Line's: a name without the prefix, or a rule not held by one. */
function reaches(file: string, text: string) {
  const out = [...names(text)].filter((name) => !/^(\.|@keyframes |@layer |--)wl-/.test(name) && !name.startsWith('--color-skyline-'));
  const root = postcss.parse(text);
  // What an at-rule gives is there for the whole page: a typeface, a property's type, a way to count, the paper.
  root.walkAtRules((rule) => {
    if (rule.name === 'font-face') {
      const family = rule.nodes?.find((d) => d.type === 'decl' && d.prop.toLowerCase() === 'font-family') as postcss.Declaration | undefined;
      const name = family?.value.replace(/["']/g, '') ?? 'without a name';
      if (name !== 'B612') out.push(`@font-face ${name}`);
    } else if (!/^(layer|keyframes|media|import)$/.test(rule.name) && !(/^(property|counter-style)$/.test(rule.name) && /^(--)?wl-/.test(rule.params))) out.push(`@${rule.name} ${rule.params}`.trim());
  });
  root.walkRules((rule) => {
    if (rule.parent?.type === 'atrule' && /keyframes$/.test((rule.parent as postcss.AtRule).name)) return;
    for (const one of rule.selectors) {
      if (file === 'tokens.css') { if (!/^(:root|\[data-wl-(theme|motion)="[a-z]+"\])$/.test(one)) out.push(one); }
      else if (!/^(\[data-wl-(theme|motion)="[a-z]+"\]\s+)?\.wl-/.test(one)) out.push(one);
    }
    rule.each((decl) => {
      if (decl.type !== 'decl') return;
      // The one plain property on the root: data-wl-theme has to be set from the same choice as today's theme.
      if (file === 'tokens.css' && !decl.prop.startsWith('--wl-') && decl.prop !== 'color-scheme') out.push(`${rule.selector} ${decl.prop}`);
      // Line gives the city drawings its colours, only inside its own parts.
      if (decl.prop.startsWith('--color-skyline-') && !rule.selectors.every((s) => s.includes('.wl-'))) out.push(`${rule.selector} ${decl.prop}`);
    });
  });
  return [...new Set(out)];
}

test('nothing of Line reaches a page of today: every name has the prefix, every rule starts with a class of Line', () => {
  for (const file of css(line)) assert.deepEqual(reaches(file, read(file)), [], file);
  assert.match(read('line.css').replace(/\/\*[\s\S]*?\*\//g, '').trim(), /^@layer wl-tokens, wl-base, wl-components, wl-pages;/, 'the order of the layers comes first');
  for (const [file, text, found] of [
    ['components/button.css', '.button { margin: 0; }', '.button'],
    ['components/button.css', '.wl-button { --space-1: 4px; }', '--space-1'],
    ['components/button.css', '@keyframes spin { to { opacity: 0; } }', '@keyframes spin'],
    ['components/button.css', '@layer components { .wl-button { margin: 0; } }', '@layer components'],
    ['base.css', 'button { margin: 0; }', 'button'],
    ['base.css', '.wl-root a, a { color: inherit; }', 'a'],
    ['tokens.css', ':root { --color-text: #fff; }', '--color-text'],
    ['tokens.css', ':root { font-size: 20px; }', ':root font-size'],
    ['tokens.css', 'body { --wl-x: 0; }', 'body'],
    ['tokens.css', ':root { --color-skyline-a: #fff; }', ':root --color-skyline-a'],
    ['fonts.css', '@font-face { font-family: "Geist"; src: url("fonts/B612-Regular.ttf"); }', '@font-face Geist'],
    ['fonts.css', '@font-face { font-family: "B612 Mono"; }', '@font-face B612 Mono'],
    ['components/button.css', '@layer wl-components { @font-face { font-family: Geist; } }', '@font-face Geist'],
    ['tokens.css', '@property --turn { syntax: "<angle>"; inherits: false; initial-value: 0deg; }', '@property --turn'],
    ['components/button.css', '@counter-style steps { system: cyclic; symbols: "-"; }', '@counter-style steps'],
    ['base.css', '@page { margin: 0; }', '@page'],
  ]) assert.ok(reaches(file, text).includes(found), `${text} is found`);
  for (const [file, text] of [
    ['base.css', '@layer wl-base { .wl-root a { color: inherit; } }'],
    ['fonts.css', '@font-face { font-family: "B612"; }'],
    ['tokens.css', '@property --wl-turn { syntax: "<angle>"; inherits: false; initial-value: 0deg; }'],
    ['components/button.css', '@counter-style wl-steps { system: cyclic; symbols: "-"; }'],
  ]) assert.deepEqual(reaches(file, text), [], text);
});

test('no class, movement, layer or property of Line has a name of today\'s styles', () => {
  const old = [
    ...readdirSync(design).filter((f) => f.endsWith('.css')).map((f) => join(design, f)),
    ...readdirSync(new URL('.', import.meta.url)).filter((f) => f.endsWith('.css')).map((f) => fileURLToPath(new URL(f, import.meta.url))),
    fileURLToPath(new URL('../tablet/tablet.css', import.meta.url)),
  ];
  assert.ok(old.length >= 8, 'the styles of today are read');
  const today = new Set(old.flatMap((file) => [...names(readFileSync(file, 'utf8'))]));
  for (const name of ['.wp-button', '@layer components', '--space-1']) assert.ok(today.has(name), name);
  const shared = (text: string) => [...names(text)].filter((name) => today.has(name));
  // Line gives today's city drawings its own colours by their names, inside its own parts (held above).
  assert.deepEqual(css(line).flatMap((file) => shared(read(file))).filter((name) => !name.startsWith('--color-skyline-')), []);
  assert.deepEqual(shared('@layer components { .wp-button { --space-1: 0; } }'), ['.wp-button', '@layer components', '--space-1']);
});

const kebab = (name: string) => name.replace(/[A-Z]/g, (c, i) => (i ? '-' : '') + c.toLowerCase());
/** The components by name in the three places that list them; what one of them lacks. */
function compare(folder: string) {
  const at = (path: string) => readFileSync(join(folder, path), 'utf8');
  const lists: Record<string, string[]> = {
    'COMPONENTS.md': [...at('COMPONENTS.md').split('\n## Components\n')[1].matchAll(/^### (\w+)$/gm)].map((m) => kebab(m[1])),
    'components/': readdirSync(join(folder, 'components')).map((f) => f.replace(/\.css$/, '')),
    'descriptions.json': Object.keys(JSON.parse(at('descriptions.json')).components).map(kebab),
  };
  const all = [...new Set(Object.values(lists).flat())].sort();
  assert.ok(all.length > 50, 'the lists are read');
  return all.flatMap((name) => Object.entries(lists).filter(([, has]) => !has.includes(name)).map(([where]) => `${name} is not in ${where}`));
}

test('every component has its style, its words and its place in COMPONENTS.md', () => {
  assert.deepEqual(compare(line), []);
  const extra = copy();
  writeFileSync(join(extra, 'components/planted-part.css'), '');
  assert.deepEqual(compare(extra), ['planted-part is not in COMPONENTS.md', 'planted-part is not in descriptions.json']);
  const without = copy();
  rmSync(join(without, 'components/globe.css'));
  assert.deepEqual(compare(without), ['globe is not in components/']);
});

/** The groups of the library. What else is in ui/, as lib/ and gallery/, holds no components. */
const GROUPS = ['base', 'form', 'overlay', 'shell', 'line', 'weather', 'data'];
const src = new URL('.', import.meta.url);
/** The components of ui/ as "base/Button", and what each lacks of its entry, its test and its scene. */
const built = () => GROUPS.filter((group) => existsSync(new URL(`ui/${group}/`, src))).flatMap((group) => readdirSync(new URL(`ui/${group}/`, src)).filter((f) => f.endsWith('.tsx')).map((f) => `${group}/${f.slice(0, -4)}`));
function lacks(components: string[], has = (path: string) => existsSync(new URL(path, src))) {
  const entries = Object.keys(JSON.parse(read('descriptions.json')).components);
  return components.flatMap((path) => {
    const name = path.split('/')[1];
    return [...(entries.includes(name) ? [] : ['no entry in descriptions.json']), ...[`ui/${path}.test.ts`, `ui/gallery/scenes/${name}.tsx`].filter((f) => !has(f)).map((f) => `no ${f}`)].map((what) => `${path}: ${what}`);
  });
}

test('every component of ui/ has its entry, its test and its scene', (t) => {
  const components = built(), names = components.map((path) => path.split('/')[1]);
  assert.ok(components.includes('base/Button'));
  assert.deepEqual(lacks(components), []);
  assert.equal(new Set(names).size, names.length, 'each name once');
  assert.deepEqual(lacks(['base/Planted'], () => false), ['base/Planted: no entry in descriptions.json', 'base/Planted: no ui/base/Planted.test.ts', 'base/Planted: no ui/gallery/scenes/Planted.tsx']);
  const waiting = Object.keys(JSON.parse(read('descriptions.json')).components).filter((name) => !names.includes(name));
  t.diagnostic(`${components.length} components are built, ${waiting.length} are not yet: ${waiting.join(', ')}`);
});

/**
 * The files and folders a tool imports, or names to read, that are not there. What a tool writes need not be there.
 * Read as text: a path put together from a template or a variable is not seen here, only when the tool runs.
 */
function missing(folder: string) {
  return readdirSync(join(folder, 'tools')).flatMap((tool) => {
    const text = readFileSync(join(folder, 'tools', tool), 'utf8').replace(/^\s*\/\/.*$/gm, '');
    const all = (pattern: RegExp) => [...text.matchAll(pattern)].map((m) => m[1]);
    const words = (list: string) => [...list.matchAll(/"([^"]+)"/g)].map((m) => m[1]);
    const writes = all(/writeFileSync\(path\.join\(\w+, "([^"]+)"/g);
    const loads = [
      ...all(/\b(?:from|import)\s*\(?\s*["']([^"'\\]+)["']/g),
      ...all(/(\w+)\s*=\s*createRequire\(/g).flatMap((name) => all(new RegExp(`\\b${name}\\(\\s*["']([^"'\\\\]+)["']`, 'g'))),
      ...all(/new URL\(\s*["'](\.[^"'\\]+)["']/g),
    ];
    const reads = [
      ...[...text.matchAll(/(["'`])(\w[\w./-]*\.(?:css|json|md|svg|js|mjs|txt|html)|\.\.\/[\w./-]+\.\w+)\1/g)].map((m) => m[2]),
      // Folders read whole: path.join(line, "icons"), at("components"), ["components", "pages"].flatMap(... path.join(line, d)).
      ...all(/path\.join\(line, ("[^"]+"(?:, "[^"]+")*)\)/g).map((list) => join(...words(list))),
      ...all(/readdirSync\(at\("([^"]+)"\)/g),
      ...all(/\[("[\w-]+"(?:,\s*"[\w-]+")*)\]\.\w+\(\(\w+\) =>[^;\n]*path\.join\(line, \w+/g).flatMap(words),
    ];
    const gone = [
      ...loads.filter((f) => (f.startsWith('.') ? !existsSync(join(folder, 'tools', f)) : !isBuiltin(f))).map((f) => (f.startsWith('.') ? join('tools', f) : f)),
      ...reads.filter((f) => !writes.includes(f) && !existsSync(join(folder, f))),
    ];
    return [...new Set(gone)].map((f) => `${tool}: ${f.replaceAll('\\', '/')}`);
  });
}

test('every file a tool of Line imports or reads is in the repository', () => {
  assert.deepEqual(missing(line), []);
  // A tool that is not run by a test counts too, and one helper less is found by its name.
  const folder = copy();
  cpSync(join(design, 'wallpapers/aircraft/a320.svg'), join(folder, '../wallpapers/aircraft/a320.svg'));
  assert.deepEqual(missing(folder), []);
  for (const [text, gone] of [
    ['import "./gone.mjs";', 'tools/gone.mjs'],
    ['import gone from "gone-package";', 'gone-package'],
    ['const load = createRequire(import.meta.url); load("./gone.cjs");', 'tools/gone.cjs'],
    ['fs.readFileSync(new URL("./gone.bin", import.meta.url));', 'tools/gone.bin'],
    ['read("gone.txt");', 'gone.txt'],
    ['read("gone.html");', 'gone.html'],
    ['fs.readdirSync(path.join(line, "gone"));', 'gone'],
    ['fs.readdirSync(at("gone"));', 'gone'],
    ['["components", "gone"].flatMap((d) => fs.readdirSync(path.join(line, d)));', 'gone'],
  ]) {
    writeFileSync(join(folder, 'tools/planted-tool.mjs'), `${text}\n`);
    assert.deepEqual(missing(folder), [`planted-tool.mjs: ${gone}`], text);
  }
  rmSync(join(folder, 'tools/planted-tool.mjs'));
  for (const file of ['tools/css.mjs', 'land.json', 'fonts.css']) rmSync(join(folder, file));
  assert.deepEqual(missing(folder).sort(), ['check-line.mjs: fonts.css', 'check-tokens.mjs: tools/css.mjs', 'gallery-data.mjs: land.json', 'planted.mjs: fonts.css', 'rules.mjs: fonts.css', 'rules.mjs: tools/css.mjs']);
  assert.match(refused(folder, 'check-line.mjs'), /css\.mjs/);
});

test('the notices name the set the line icons come from, with both its licences', () => {
  const notices = readFileSync(join(design, '../THIRD-PARTY-NOTICES.md'), 'utf8').replaceAll('\r\n', '\n');
  assert.match(notices, /^\| Lucide, with icons from Feather \|.*ISC; MIT/m);
  const text = notices.split('### Lucide, with icons from Feather\n')[1].split('\n### ')[0];
  for (const said of ['ISC License', 'Copyright (c) 2026 Lucide Icons and Contributors', 'The MIT License (MIT) (for the icons listed above)', 'Copyright (c) 2013-present Cole Bemis']) assert.ok(text.includes(said), said);
});
