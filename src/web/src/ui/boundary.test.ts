// The library knows nothing of the app: a file of ui/ brings in React, other files of ui/ and the design system Line, and
// has no way of its own to the core, the address, the storage or raw HTML.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { posix } from 'node:path';
import { test } from 'node:test';
import { parseSync } from 'vite';

const ui = new URL('./', import.meta.url);
/** The gallery's own page is no component: it reads which scene is asked for, finds the scenes by their files, and draws. */
const PAGE = 'ui/gallery/main.tsx', PAGE_MAY = ['location', 'import.meta', 'react-dom/client'];

/** The one file that puts something into the browser's top layer: what is open there keeps its order, and one Escape closes one thing. */
const LAYER = 'ui/overlay/layer.ts', TOP = ['showPopover', 'hidePopover', 'togglePopover', 'showModal', 'popover', 'popoverTarget', 'requestFullscreen'];

const PACKAGES = ['react', 'react-dom'];
/** The one package beside React, for the one file that makes a code of an address. It asks nothing and draws nothing. */
const CODE = { path: 'ui/lib/qr.ts', from: 'qrcode-generator' };
/** Names no file may use, in whatever way: called, read from the window, or in quotes. */
const NAMES = ['fetch', 'XMLHttpRequest', 'WebSocket', 'WebTransport', 'RTCPeerConnection', 'EventSource', 'sendBeacon', 'Image', 'Worker', 'SharedWorker', 'serviceWorker', 'importScripts',
  'BroadcastChannel', 'MessageChannel', 'postMessage', 'localStorage', 'sessionStorage', 'indexedDB', 'caches', 'cookie', 'location', 'pushState', 'replaceState',
  'innerHTML', 'outerHTML', 'insertAdjacentHTML', 'dangerouslySetInnerHTML', 'setHTML', 'setHTMLUnsafe', 'parseHTMLUnsafe', 'createContextualFragment', 'DOMParser', 'srcDoc', 'srcdoc', 'eval', 'Function', 'require', 'defaultView'];
/** Plain words a component may use for its own things, as a list's `open`; not the browser's own of that name. */
const BROWSERS = ['open', 'history', 'write', 'writeln'];
const GLOBAL = /^(window|document|globalThis|self|top|parent|frames)$/;
/** The window under any of these names may be read from, and not handed on under another name. */
const WINDOW = /^(window|globalThis|self)$/;
/** What stands inside brackets, `as`, `!`, `satisfies` and `?.`. */
const bareOf = (n: any): any => (/^(TS(As|NonNull|Satisfies)Expression|TSTypeAssertion|ParenthesizedExpression|ChainExpression)$/.test(n?.type) ? bareOf(n.expression) : n);

/** Where an import leads, from src/: "ui/base/Icon.tsx", "../../../design-system/line/sky.json". A package stays as it is. */
const leads = (path: string, from: string) => (from.startsWith('.') ? posix.join(posix.dirname(path), from) : from);
const allowed = (path: string, to: string) => PACKAGES.includes(to) || (path === CODE.path && to === CODE.from) || to.startsWith('../../../design-system/line/')
  // A component does not draw with a part of the gallery.
  || (to.startsWith('ui/') && (path.startsWith('ui/gallery/') || !to.startsWith('ui/gallery/')));

/** What a file brings in or uses that it may not; the path is from src/. */
function wrong(path: string, text: string): string[] {
  const { program, errors } = parseSync(path, text);
  assert.deepEqual(errors, [], path);
  const found: string[] = [];
  const say = (n: any, what: string) => { if (path !== PAGE || !PAGE_MAY.includes(what)) found.push(`${path}:${text.slice(0, n.start).split('\n').length} ${what}`); };
  /** The names the file gives itself: variables, parameters, functions and imports. */
  const own = new Set<string>();
  const names = (n: any): void => {
    if (n?.type === 'Identifier') own.add(n.name);
    else if (n) for (const part of [...(n.properties ?? []), ...(n.elements ?? []), n.value, n.left, n.argument]) if (typeof part?.type === 'string') names(part);
  };
  const nameOf = (one: any): string => {
    const n = bareOf(one);
    return n?.type === 'Identifier' ? n.name : n?.type === 'Literal' ? String(n.value) : n?.type === 'TemplateLiteral' && !n.expressions.length ? n.quasis[0].value.cooked : '';
  };
  /** window, or window.document: its last name is the browser's. */
  const isGlobal = (one: any): boolean => {
    const n = bareOf(one);
    return (n?.type === 'Identifier' && GLOBAL.test(n.name) && !own.has(n.name)) || (n?.type === 'MemberExpression' && GLOBAL.test(nameOf(n.property)) && isGlobal(n.object));
  };
  const gather = (n: any) => {
    if (n.type !== 'VariableDeclarator' || !isGlobal(n.init)) names(n.id);
    names(n.param);
    for (const one of [n.params, n.parameters]) if (Array.isArray(one)) one.forEach(names);
    if (/^Import.*Specifier$/.test(n.type)) names(n.local);
    for (const child of Object.values(n).flat() as any[]) if (typeof child?.type === 'string') gather(child);
  };
  gather(program);
  /** Names that are no use of a value, as the key of an object; and the window where it is only read from. */
  const quiet = new Set<any>(), read = new Set<any>();
  const look = (n: any) => {
    for (const one of [n.computed ? undefined : n.key, n.label, n.imported, n.exported]) quiet.add(one);
    if (n.type === 'MemberExpression') {
      if (!n.computed) quiet.add(n.property);
      read.add(bareOf(n.object));
      if (BROWSERS.includes(nameOf(n.property)) && isGlobal(n.object)) say(n, nameOf(n.property));
    }
    if (n.type === 'UnaryExpression' && n.operator === 'typeof') read.add(bareOf(n.argument));
    if (n.type === 'TSTypeQuery') read.add(n.exprName);
    if (n.type === 'TSQualifiedName') { read.add(n.left); quiet.add(n.right); }
    if (n.type === 'VariableDeclarator' && n.id.type === 'ObjectPattern' && isGlobal(n.init)) {
      read.add(bareOf(n.init));
      for (const p of n.id.properties) {
        const taken = p.type === 'RestElement' ? '...' : nameOf(p.key);
        quiet.add(p.value);
        if (taken === '...' || BROWSERS.includes(taken) || WINDOW.test(taken)) say(p, taken);
      }
    }
    if (n.type === 'Identifier' && BROWSERS.includes(n.name) && !own.has(n.name) && !quiet.has(n)) say(n, n.name);
    if (!quiet.has(n) && !read.has(n) && WINDOW.test(n.type === 'MemberExpression' ? nameOf(n.property) : n.type === 'Identifier' ? n.name : '') && isGlobal(n)) say(n, nameOf(n.type === 'MemberExpression' ? n.property : n));
    // The word "Image" on a label is no use of it.
    if (n.type === 'JSXAttribute' && n.value?.type === 'Literal') { look(n.name); return; }
    if (/^(Import|Export(Named|All))Declaration$|^ImportExpression$|^TSImportType$/.test(n.type)) {
      const source = n.source ?? n.argument;
      if (source && !allowed(path, leads(path, String(source.value ?? source.literal?.value ?? text.slice(source.start, source.end))))) say(n, String(source.value ?? text.slice(source.start, source.end)));
    }
    if (n.type === 'MetaProperty' && n.meta.name === 'import') say(n, 'import.meta');
    const name = /^(JSX)?Identifier$/.test(n.type) ? n.name : n.type === 'Literal' ? n.value : n.type === 'TemplateElement' ? n.value.cooked : undefined;
    if (NAMES.includes(name) || (path !== LAYER && TOP.includes(name))) say(n, name);
    for (const child of Object.values(n).flat() as any[]) if (typeof child?.type === 'string') look(child);
  };
  look(program);
  return found;
}

test('every file of ui/ keeps to the library', () => {
  const files = (readdirSync(ui, { recursive: true }) as string[]).map((f) => f.replaceAll('\\', '/')).filter((f) => /\.[jt]sx?$/.test(f) && !/\.test\.ts$/.test(f));
  assert.ok(files.includes('base/Button.tsx') && files.includes('gallery/main.tsx'), 'the files are read');
  assert.deepEqual(files.flatMap((f) => wrong(`ui/${f}`, readFileSync(new URL(f, ui), 'utf8'))), []);
});

test('risk 3: each way out of the library is found, with its file and line', () => {
  for (const [bad, what] of [
    ["import { live } from '../../wire/select.ts';", '../../wire/select.ts'],
    ["import type { Snapshot } from '../../state.ts';", '../../state.ts'],
    ["export { answer } from '../../answer.ts';", '../../answer.ts'],
    ["export * from '../../answer.ts';", '../../answer.ts'],
    ["const x = await import('../../answer.ts');", '../../answer.ts'],
    ["const x = await import(name);", 'name'],
    ["import '../../app.css';", '../../app.css'],
    ["import '../../../../../design-system/tokens.css';", '../../../../../design-system/tokens.css'],
    ["import QR from 'qrcode-generator';", 'qrcode-generator'],
    ["import { createRoot } from 'react-dom/client';", 'react-dom/client'],
    ["import { State } from '../gallery/State.tsx';", '../gallery/State.tsx'],
    ["const x = import.meta.glob('./*.svg');", 'import.meta'],
    ["void fetch('/api/state');", 'fetch'],
    ["void window['fetch']('/api/state');", 'fetch'],
    ["const { fetch: ask } = window;", 'fetch'],
    ["new WebSocket('ws://example.test');", 'WebSocket'],
    ["new EventSource('/x');", 'EventSource'],
    ["navigator.sendBeacon('/x');", 'sendBeacon'],
    ["localStorage.setItem('a', 'b');", 'localStorage'],
    ["window.sessionStorage.clear();", 'sessionStorage'],
    ["location.reload();", 'location'],
    ["const at = document.location.href;", 'location'],
    ["document.cookie = 'a=b';", 'cookie'],
    ["document.body.innerHTML = words;", 'innerHTML'],
    ["const x = <p dangerouslySetInnerHTML={{ __html: words }} />;", 'dangerouslySetInnerHTML'],
    ["new Image().src = 'http://example.test/a.png';", 'Image'],
    ["window.open('http://example.test');", 'open'],
    ["open('http://example.test');", 'open'],
    ["window['open']('/x');", 'open'],
    ["const { open: show } = window;", 'open'],
    ["const show = open;", 'open'],
    ["globalThis.window.open('/x');", 'open'],
    ["(window as any).open('/x');", 'open'],
    ["window!.open('/x');", 'open'],
    ["window?.open('/x');", 'open'],
    ["((window as unknown) as any)!['open']('/x');", 'open'],
    ["(window satisfies Window).open('/x');", 'open'],
    ["(open as any)('/x');", 'open'],
    ["const x = <button onClick={open} />;", 'open'],
    ["(window as any).history.back();", 'history'],
    ["window!.history.back();", 'history'],
    ["(history as any).back();", 'history'],
    ["(document as any).write('<p>');", 'write'],
    ["document!.write('<p>');", 'write'],
    ["(window as any).document!.write('<p>');", 'write'],
    ["const { open: show } = window as any;", 'open'],
    ["const w = window;", 'window'],
    ["const w = window as any;", 'window'],
    ["let w; w = globalThis;", 'globalThis'],
    ["show(self);", 'self'],
    ["const w = { window };", 'window'],
    ["const w = window.window;", 'window'],
    ["const { window: w } = globalThis;", 'window'],
    ["const { ...w } = window;", '...'],
    ["const show = ({ open: it } = window) => it;", 'window'],
    ["document.defaultView!.open('/x');", 'defaultView'],
    ["const { defaultView: w } = document;", 'defaultView'],
    ["new Worker('/x.js');", 'Worker'],
    ["new BroadcastChannel('a');", 'BroadcastChannel'],
    ["void navigator.serviceWorker.register('/x.js');", 'serviceWorker'],
    ["parent.postMessage('a', '*');", 'postMessage'],
    ["void caches.open('a');", 'caches'],
    ["history.back();", 'history'],
    ["window.history.back();", 'history'],
    ["new Function('return 1')();", 'Function'],
    ["document.write('<p>');", 'write'],
    ["place.setHTMLUnsafe(words);", 'setHTMLUnsafe'],
    ["document.createRange().createContextualFragment(words);", 'createContextualFragment'],
    ["const x = <iframe srcDoc={words} />;", 'srcDoc'],
    ["box.showPopover();", 'showPopover'],
    ["box['showPopover']();", 'showPopover'],
    ["const x = <div popover=\"manual\" />;", 'popover'],
    ["const x = <button popoverTarget=\"a\" />;", 'popoverTarget'],
    ["box.setAttribute('popover', 'manual');", 'popover'],
    ["dialog.showModal();", 'showModal'],
  ]) assert.deepEqual(wrong('ui/base/Sample.tsx', `// A sample.\n${bad}\n`), [`ui/base/Sample.tsx:2 ${what}`], bad);
});

test('risk 3: the address can\'t be changed through the history', () => {
  assert.deepEqual(wrong('ui/base/Sample.tsx', "history.pushState(null, '', '/x');"), ['history', 'pushState'].map((what) => `ui/base/Sample.tsx:1 ${what}`));
});

test('what a component needs is allowed, and a comment is no use', () => {
  for (const good of [
    "import { useId } from 'react';", "import { createPortal } from 'react-dom';", "import { Icon } from './Icon.tsx';", "import { curve } from '../lib/chart.ts';",
    "import sky from '../../../../../design-system/line/sky.json';", '// Never fetch, never innerHTML.', "const x = <p>The location of the airport</p>;", 'const x = <Icon name="image" label="Image" />;',
    "export const List = ({ open, onOpen }: P) => <Popover open={open} history={list.history} />;", "const [open, setOpen] = useState(false); const x = open;", "const open = () => setOpen(true); open();", "file.write(line); dialog.open();",
    "const wide = typeof window !== 'undefined' && window.matchMedia('(min-width: 1px)').matches;", "const { innerWidth } = window; const x = (window as any).wlIcons;", "type W = typeof window;",
    "interface P { open: boolean; onOpen(open: boolean): void; self?: string }", "const x = { open: true, window: 1, self: 2 }; const y = x.self;", "class Self { open = false; write() { return this.open; } }",
  ]) assert.deepEqual(wrong('ui/base/Sample.tsx', good), [], good);
  assert.deepEqual(wrong(PAGE, "import { createRoot } from 'react-dom/client';\nconst x = import.meta.glob('./scenes/*.tsx'), y = location.search;"), []);
  assert.deepEqual(wrong(LAYER, "box.setAttribute('popover', 'manual'); box.showPopover();"), []);
  assert.equal(wrong(PAGE, "void fetch('/x');\nimport '../../answer.ts';").length, 2);
});
