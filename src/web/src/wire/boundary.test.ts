// The layers of the new pages: which file may know what. The five rules are those of the wiring file.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { fieldsOf, file, imports, pageFiles, under, withoutComments } from '../testing/wire.ts';

type Files = [path: string, text: string][];
const newFiles = (): Files => ['ui/', 'wire/', 'stage/', 'pages/'].flatMap(pageFiles).filter(([p]) => /\.tsx?$/.test(p));
const oldFiles = (): Files => under('src/web/src/', /\.tsx?$/).map((f) => f.slice('src/web/src/'.length)).filter((f) => !/^(ui|wire|stage|pages|testing)\/|\.test\.ts$/.test(f))
  .map((f) => [f, file(`src/web/src/${f}`)]);

/** Where an import leads, from src/: "wire/select.ts". A package stays as it is. */
const leads = (path: string, from: string) => (from.startsWith('.') ? new URL(from, `file:///${path}`).pathname.slice(1) : from);
const top = Object.fromEntries(['Snapshot', 'Snapshot.flight'].map((t) => [t, [...fieldsOf(file('src/web/src/state.ts'), t)!.keys()].join('|')]));
/** A field read of a snapshot: `snapshot.flight`, `s.values`, `snapshot?.flight?.plan`. */
const reads = new RegExp(`\\b(?:s|snap|snapshot|state\\.snapshot)\\??\\.(?:${top.Snapshot})\\b|\\bflight\\??\\.(?:${top['Snapshot.flight']})\\b`);
/** A request of its own; a function of that name within an object is another thing. */
const asks = /(?<![.\w])fetch\(|new WebSocket\(/;

function wrong(files: Files): string[] {
  return files.flatMap(([path, text]) => {
    const code = withoutComments(text), folder = path.split('/')[0], brought = imports(text).map((i) => ({ ...i, to: leads(path, i.from) }));
    const say = (rule: number, what: string) => `${path}: rule ${rule}, ${what}`;
    const react = (to: string) => /^react(-dom)?(\/|$)/.test(to);
    return [
      ...(folder === 'ui' ? brought.filter(({ to }) => !/^(ui|design-system\/line)\//.test(to) && !react(to) && !(path === 'ui/lib/qr.ts' && to === 'qrcode-generator')).map(({ to }) => say(1, to)) : []),
      ...(folder === 'stage' ? [
        ...brought.filter(({ to, type }) => react(to) || /^(answer|session|airports)\.ts$|^(ui|pages|components)\//.test(to) || (to.startsWith('wire/') && !/^wire\/(select|format|names|rows|zone)[\w.]*\.ts$/.test(to))
          || (to === 'state.ts' && !type) || /\.tsx$|^use[A-Z]/.test(to)).map(({ to }) => say(2, to)),
        ...(/\b(document|window|location|navigator)\b\??\.|\bDate\.now\(|new Date\(\)|\bMath\.random\(/.exec(code) ?? []).slice(0, 1).map((m) => say(2, m)),
      ] : []),
      ...(folder === 'pages' ? [
        ...brought.filter(({ to, names }) => to === 'answer.ts' || to === 'wire/select.ts' || (to === 'state.ts' && /\bSnapshot\b/.test(names))).map(({ to }) => say(3, to)),
        ...(reads.exec(code) ?? []).slice(0, 1).map((m) => say(3, m)),
      ] : []),
      ...(asks.test(code) && !['answer.ts', 'session.ts'].includes(path) ? [say(4, 'asks the core by itself')] : []),
      // The functions that send are for the rows of the presses; actions.ts alone calls a row.
      ...(['ui', 'stage', 'pages', 'wire'].includes(folder) && !path.startsWith('wire/presses/') && path !== 'wire/actions.ts'
        ? [...brought.filter(({ to, type }) => to === 'answer.ts' && !type).map(({ to }) => say(5, to)), ...(/\.send\b|\.leads\b/.exec(code) ?? []).map((m) => say(5, m))] : []),
      // Only select.ts names a field of the snapshot.
      ...(['stage', 'wire'].includes(folder) && path !== 'wire/select.ts' ? (reads.exec(code) ?? []).slice(0, 1).map((m) => say(3, `${m} is for wire/select.ts`)) : []),
    ];
  });
}

test('the layers hold', () => {
  const files = [...newFiles(), ...oldFiles()];
  assert.ok(files.length > 110, `${files.length} files`);
  assert.deepEqual(wrong(files), []);
});

test('each rule finds what breaks it', () => {
  const broken = (path: string, text: string) => wrong([[path, text]]).length;
  const breaks: [string, string][] = [
    ['ui/Button.tsx', "import type { Snapshot } from '../state.ts';"], ['ui/Button.tsx', "import { say } from '../wire/names.ts';"], ['ui/a/Button.tsx', "import { x } from '../../tips.ts';"], ['ui/data/QrCode.tsx', "import qrcode from 'qrcode-generator';"], ['ui/Button.tsx', "import { x } from 'jsdom';"], ['ui/a/Button.tsx', "import '../../../../../design-system/tokens.css';"],
    ['stage/cruise.ts', "import { useState } from 'react';"], ['stage/cruise.ts', "import { getLock } from '../answer.ts';"], ['stage/cruise.ts', "import { createActions } from '../wire/actions.ts';"],
    ['stage/cruise.ts', 'export const x = () => document.title;'], ['stage/cruise.ts', 'export const x = () => window.innerWidth;'], ['stage/cruise.ts', 'export const x = () => Date.now();'], ['stage/cruise.ts', 'export const x = (s: S) => s.flight;'],
    ['pages/Fly.tsx', "import { live } from '../wire/select.ts';"], ['pages/Fly.tsx', "import type { Snapshot } from '../state.ts';"], ['pages/Fly.tsx', 'export const x = ({ snapshot }: P) => snapshot?.flight;'],
    ['ui/a.ts', "export const x = () => fetch('/api/state');"], ['tips.ts', "export const x = () => new WebSocket('ws://example.test');"],
    ['wire/other.ts', "import { postStart } from '../answer.ts';"], ['pages/Fly.tsx', "export const x = (r: R) => r.send({});"], ['wire/other.ts', 'export const x = (snapshot: S) => snapshot.flight;'],
  ];
  for (const [path, text] of breaks) assert.ok(broken(path, text) > 0, `${path}: ${text}`);
  assert.ok(broken('pages/Fly.tsx', "import { postStart } from '../answer.ts';") > 0);
  const fine: [string, string][] = [
    ['ui/Button.tsx', "import { useId } from 'react';\nimport { Icon } from './Icon.tsx';"], ['ui/shell/Sky.tsx', "import sky from '../../../../../design-system/line/sky.json';"], ['stage/cruise.ts', "import type { Snapshot } from '../state.ts';\nimport { live } from '../wire/select.ts';\nimport { formatTime } from '../wire/format.ts';\n// document.title, as told"],
    ['pages/Fly.tsx', "import type { Actions } from '../wire/actions.ts';\nimport { Button } from '../ui/Button.tsx';"], ['wire/place.ts', "import type { LockState } from '../answer.ts';"],
  ];
  for (const [path, text] of fine) assert.deepEqual(wrong([[path, text]]), [], path);
});

test('beside the four folders only the start of the page knows them, and the pure helpers', () => {
  const reached = new Set<string>(), files = new Map(under('src/web/src/', /\.tsx?$/).map((f) => f.slice('src/web/src/'.length)).map((f) => [f, f]));
  const into: string[] = [], isNew = (p: string) => /^(ui|wire|stage|pages)\//.test(p);
  const go = (path: string) => {
    if (reached.has(path) || !files.has(path)) return;
    reached.add(path);
    if (/\.tsx?$/.test(path)) for (const { from } of imports(file(`src/web/src/${path}`))) {
      const to = leads(path, from);
      if (!isNew(path) && isNew(to)) into.push(`${path} to ${to}`);
      go(to);
    }
  };
  go('main.tsx');
  assert.ok(reached.has('App.tsx') && reached.size > 60, `${reached.size} files`);
  // Pure helpers, each by its name: there is no second copy.
  const shared = ['labels', 'profile'].map((name) => `ui/lib/${name}.ts`);
  assert.deepEqual(shared.filter((way) => !into.some((one) => one.endsWith(` to ${way}`))), [], 'each shared one is still asked for');
  assert.deepEqual(into.filter((way) => !shared.includes(way.split(' to ')[1])).sort(), [
    'App.tsx to pages/LineApp.tsx', 'App.tsx to pages/around/Lock.tsx', 'App.tsx to stage/values.ts', 'App.tsx to wire/actions.ts', 'main.tsx to ui/base/theme.ts', 'main.tsx to wire/keep.ts', 'useLiveState.ts to wire/actions.ts',
  ]);
});
