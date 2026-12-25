// Every page of the new look is held against the real program (npm run test:line): this names the one that is not, and holds what the run may do.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { answerTo, within } from '../../scripts/held.mjs';
import { isPage } from '../ui/gallery/scene.ts';
import { beforeGets, beforeViews } from './beforeViews.ts';
import { keptOf, notHeld, pageViews } from './pageViews.ts';

const shots = new URL('../../gallery-shots/', import.meta.url);
/** The page scenes with their kept pictures, by their views. */
const scenes = (readdirSync(new URL('../ui/gallery/scenes/', import.meta.url), { recursive: true }) as string[]).filter((f) => f.endsWith('.tsx')).map((f) => f.slice(0, -4).replaceAll('\\', '/')).filter(isPage)
  .map((scene) => [scene, [...keptOf(readdirSync(new URL(`${scene}/`, shots))).keys()]] as const);
const reason = (scene: string, view: string) => { const said = notHeld[scene] ?? notHeld[scene.split('/')[0]]; return typeof said === 'string' ? said : said?.[view]; };
/** The views with kept pictures that nobody holds. */
const missing = (all: typeof pageViews) => scenes.flatMap(([scene, views]) => views.filter((view) => !all[scene]?.[view] && !reason(scene, view)).map((view) => [scene, view].filter(Boolean).join('/')));

test('every page scene with kept pictures is held against the program, or says why not', () => {
  assert.ok(scenes.length > 30 && scenes.every(([, views]) => views.length), 'the scenes and their pictures are found');
  assert.deepEqual(missing(pageViews), [], 'add it to pageViews (src/testing/pageViews.ts), or to notHeld with its reason');
  const { flows, ...others } = pageViews;
  assert.equal(missing(others).length, Object.keys(flows).length, 'one that is left out is named');
});

test('what is held or excused is there, and nothing is both', () => {
  const kept = new Map(scenes);
  for (const [scene, views] of Object.entries(pageViews)) assert.ok(kept.has(scene) && Object.keys(views).some((view) => kept.get(scene)!.includes(view)), scene);
  for (const [scene, why] of Object.entries(notHeld)) {
    const at = scenes.filter(([name]) => name === scene || name.startsWith(`${scene}/`)), views = typeof why === 'string' ? null : why;
    assert.ok(at.length, `${scene} is no page`);
    for (const said of views ? Object.values(views) : [why as string]) assert.ok(said.length > 20, scene);
    if (!views) assert.ok(!pageViews[scene], `${scene} is held`);
    for (const view of Object.keys(views ?? {})) assert.ok(kept.get(scene)!.includes(view) && !pageViews[scene]?.[view], `${scene}/${view}`);
  }
});

test('risk 2: only the program itself is asked, it is only read, and what is sent never leaves the run', () => {
  const own = 'http://127.0.0.1:50001/', ask = (url: string, method = 'GET', answers = {}) => answerTo({ url, method }, own, answers);
  for (const url of ['https://example.test/x', 'http://127.0.0.1:48800/', 'http://localhost:50001/', 'https://127.0.0.1:50001/', 'http://127.0.0.1.example.test:50001/']) assert.match(ask(url)!.wrong!, /not an address of the program/, url);
  assert.equal(ask(`${own}assets/page.js`), null);
  assert.equal(ask(`${own}api/lock`), null, 'what is only read the program answers');
  for (const method of ['POST', 'PUT', 'DELETE']) assert.match(ask(`${own}api/flights/x/cancel`, method)!.wrong!, /something would be sent/, method);
  // A press of a scene that sends is answered here, and goes nowhere.
  assert.deepEqual([ask(`${own}api/flights/x/cancel`, 'POST', { 'flights/': { refuse: { error: 1 }, status: 409 } })!.status, ask(`${own}api/setup/tools`, 'POST', { setup: { a: 1 }, 'setup/tools': { b: 2 } })!.body!.toString()], [409, '{"b":2}']);
  // The run looks at every request, before the first page, and starts the program on its example flight alone.
  const run = readFileSync(new URL('../../scripts/lineLook.mjs', import.meta.url), 'utf8'), held = readFileSync(new URL('../../scripts/held.mjs', import.meta.url), 'utf8');
  assert.ok(run.indexOf('await guard(') > 0 && run.indexOf('await guard(') < run.indexOf('openHeld(page'));
  assert.match(run, /await startProgram\(\);/);
  assert.match(held, /Fetch\.enable', \{ patterns: \[\{ urlPattern: '\*' \}\] \}/);
  assert.doesNotMatch(run + held, /Fetch\.disable/);
});

test('before a flight the run answers each read as the scene was made, so that no word comes from the example flight', () => {
  const own = 'http://127.0.0.1:50001', reads = ['/api/airline/lists', '/api/events', '/api/simbrief/profiles?', '/api/setup'];
  for (const [name, view] of Object.entries(beforeViews)) for (const url of reads) {
    const said = answerTo({ url: own + url, method: 'GET' }, own, pageViews.before[name]().answers);
    assert.ok(said?.body, `${name}: ${url} is left to the program`);
    assert.deepEqual(JSON.parse(said.body.toString()), JSON.parse(JSON.stringify(beforeGets(view())[url]())), `${name}: ${url}`);
  }
});

test('risk 1: only what a scene says is not its own is left out of the comparison', () => {
  const grey = (n: number) => ({ width: 4, height: 2, data: Buffer.alloc(32, n) }), kept = grey(1), now = grey(2);
  assert.ok(within(kept, now, null) === kept);
  const part = within(kept, now, [[1, 0, 3, 1]]);
  assert.deepEqual([...part.data].filter((_, i) => i % 4 === 0), [2, 1, 1, 2, 2, 2, 2, 2]);
  // The parts alone: a whole page has none of this, so that no page is held in pieces.
  const pieces = Object.entries(pageViews).filter(([, views]) => Object.values(views).some((make) => make().only)).map(([scene]) => scene);
  assert.deepEqual(pieces, ['around', 'standing', 'resume']);
});
