// The notices an airline wants read first, as the scripts of its pages tell them, on an invented page with the real one's words and parts.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { JSDOM } from 'jsdom';

const root = new URL('../../../../', import.meta.url), read = (path: string) => readFileSync(new URL(path, root), 'utf8').replaceAll('\r\n', '\n');
// signIn() and robot(), which the core puts before every script.
const signs = [...read('src/WayPoint.Core/Pages/SessionState.cs').matchAll(/= """\n([\s\S]*?)\n\s*""";/g)].map((m) => m[1]).join('\n');
const folder = 'src/WayPoint.Plugins/Vamsys/', header = read('tests/fixtures/vamsys-page/header.html').replaceAll('{pilot}', 'EXA0000');
const LOOKS = { signIn: 'look', list: 'list', booking: 'look', jumpseat: 'look', events: 'look' } as const;

const SENTENCE = '<div role="alert"><strong>Unread Notices</strong> You have some unread Must Read notices. You must read them before continuing.</div>';
const row = (n: number, unread = true) => `<tr${unread ? ' class="notam-must-read"' : ''}><td>${unread ? 'Must Read' : 'Read'}</td><td><a href="/phoenix/notams/${n}">Invented notice ${n}</a></td></tr>`;
const table = (...rows: string[]) => `<table><tr><th>Priority</th><th>Status</th></tr>${rows.join('')}</table>`;
const NEXT = '<button type="button" aria-label="Next page">2</button>';

interface Told { ready: boolean; signIn: boolean; notices?: { said: boolean; listed: boolean; unread: number | null; marked: boolean }; pilot?: string | null; listRead?: boolean }

async function opened(path: string, body: string) {
  const { window } = new JSDOM(`<!doctype html><body>${header}${body}</body>`, { url: `https://airline.example${path}`, runScripts: 'outside-only' });
  if (window.document.readyState !== 'complete') await new Promise((done) => { window.addEventListener('load', done, { once: true }); });
  // jsdom lays nothing out: all shows but what is hidden.
  const shows = (e: Element) => !e.closest('[hidden], script');
  Object.assign(window.Element.prototype, {
    getClientRects(this: Element) { return shows(this) ? [1] : []; }, getBoundingClientRect(this: Element) { return shows(this) ? { width: 9, height: 9 } : { width: 0, height: 0 }; },
  });
  window.Range.prototype.getClientRects = function (this: Range) { return (shows(this.startContainer.parentElement!) ? [1] : []) as unknown as DOMRectList; };
  const pressed: string[] = [];
  for (const type of ['click', 'mousedown', 'pointerdown', 'submit', 'input']) window.addEventListener(type, (e) => { pressed.push(`${type} ${(e.target as Element).textContent}`); e.preventDefault(); }, true);
  const ask = (file: string, command: object): Told & { done?: boolean } => JSON.parse(JSON.stringify(window.eval(`(function (command) {\n${signs}\n${read(`${folder}${file}.js`)}\n})`)(command)));
  return { window, pressed, ask, each: () => Object.entries(LOOKS).map(([file, look]) => [file, ask(file, { do: look })] as const) };
}

test('the sentence is told at any address, with the unread rows counted and the pilot signed in', async () => {
  // A field that looks like the first step of a sign-in stands on the page too.
  const page = await opened('/phoenix/elsewhere', `<input name="username">${SENTENCE}${table(row(1), row(2), row(3, false))}`);
  for (const [file, told] of page.each()) assert.deepEqual([told.signIn, told.notices], [false, { said: true, listed: false, unread: 2, marked: true }], file);
  assert.deepEqual([page.ask('list', { do: 'list' }).pilot, page.ask('list', { do: 'list' }).listRead], ['EXA0000', false]);
});

test('the address of the notices is told without the sentence, and a number only when it is sure', async () => {
  for (const [body, unread] of [[table(row(1), row(2)), 2], [table(row(1, false)), null], ['', null], [`${table(row(1), row(2))}${NEXT}`, null], [`${table(row(1))}${NEXT.replace('<button', '<button disabled')}`, 1]] as const)
    for (const [file, told] of (await opened('/phoenix/notams', body)).each()) assert.deepEqual(told.notices, { said: false, listed: true, unread, marked: body.includes('class="notam-must-read"') }, `${file}: ${body}`);
});

test('one notice being read, a hidden sentence, a sign-in there and every other page tell of none', async () => {
  for (const [path, body] of [['/phoenix/notams/12', '<h1>Invented notice</h1>'], ['/phoenix/flight-center/routes', `<div hidden>${SENTENCE}</div>`], ['/phoenix/flight-center/routes', `<script>"You have some unread Must Read notices."</script>`], ['/phoenix/notams', '<input type="password">']])
    for (const [file, told] of (await opened(path, body)).each()) assert.equal(told.notices, undefined, `${file} at ${path}`);
});

test('risk 2: no command of any script presses, follows or fills in anything while notices stand', async () => {
  for (const path of ['/phoenix/notams', '/phoenix/flight-center/routes']) {
    const page = await opened(path, `${SENTENCE}${table(row(1))}<button type="button">Dispatch</button><select aria-label="Per page"><option>10</option><option>50</option></select>${NEXT}<a rel="next" href="#">Next</a>`);
    page.each();
    for (const file of Object.keys(LOOKS)) for (const [, does] of read(`${folder}${file}.js`).matchAll(/command\.do [!=]== '(\w+)'/g)) {
      if (['look', 'list', 'aircraftList'].includes(does)) continue;
      const said = page.ask(file, { do: does, origin: page.window.performance.timeOrigin, path, from: 'XEXA', to: 'XEXB', icao: 'XEXB', row: null, seen: {} });
      assert.deepEqual(said, file === 'booking' ? { done: false, notices: true } : { done: false }, `${file} ${does}`);
    }
    assert.deepEqual([page.pressed, page.window.location.pathname], [[], path]);
  }
});
