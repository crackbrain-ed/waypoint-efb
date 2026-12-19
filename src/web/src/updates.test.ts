import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source } from './testing/dom.ts';
import type { Snapshot, UpdateView } from './state.ts';
import { load } from './testing/snapshots.ts';
import { BUILD, REPO, VERSION } from './version.ts';

after(close);
const { AboutCard } = await source('/src/components/AboutCard.tsx');
const { StartHeader } = await source('/src/components/Header.tsx');

function drawn(element: unknown) {
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  act(() => root.render(element as never));
  return { host, done: () => { act(() => root.unmount()); host.remove(); } };
}

const { useUpdatePrompt } = await source('/src/useUpdatePrompt.ts');
const { Banner } = await source('/src/components/Banner.tsx');

const none: UpdateView = { state: 'none', version: null, build: null, newBuild: false, inApp: false, prompt: false, failed: false, checkedAt: null, couldNotCheck: false };
const newer: UpdateView = { ...none, state: 'newer', version: '1.0.7', build: 1, inApp: true, prompt: true, checkedAt: '2026-01-10T14:05:00Z' };
const rebuilt: UpdateView = { ...newer, version: VERSION, build: BUILD + 1, newBuild: true, inApp: false };
const bySetup = 'Run Setup.exe from the download page. If it says wayPoint is already installed, choose Repair. Your settings and flights stay.';

const about = (update: UpdateView | undefined, more: object = {}) => drawn(createElement(AboutCard, { update, ...more }));
const row = (update: UpdateView, more: object = {}) => {
  const { host, done } = about(update, more);
  const at = host.querySelector('.wp-about__update')!;
  const said = [[...at.querySelectorAll('p')].map((p) => p.textContent), [...at.querySelectorAll('button, a')].map((x) => x.textContent)];
  done();
  return said;
};

test('About says what the last look found, and when', () => {
  const at = { checkedAt: '2026-01-10T14:05:00Z' };
  assert.deepEqual(row(none), [[], ['Check now']]);
  assert.deepEqual(row({ ...none, ...at, state: 'latest' }), [['This is the latest version.', 'Last checked 14:05Z'], ['Check now']]);
  assert.deepEqual(row({ ...none, ...at, state: 'ahead' }), [['This build is newer than the published one.', 'Last checked 14:05Z'], ['Check now']]);
  assert.deepEqual(row({ ...none, couldNotCheck: true }), [["Couldn't check. Try again later."], ['Check now']]);
  assert.deepEqual(row(newer), [[`wayPoint 1.0.7 is out. You have ${VERSION}.`, 'Last checked 14:05Z'], ['Update and restart', 'Check now']]);
  assert.deepEqual(row({ ...newer, prompt: false })[1], ['Update and restart', 'Check now']);
  assert.deepEqual(row(rebuilt), [[`A newer build of wayPoint ${VERSION} is out: build ${BUILD + 1}. You have build ${BUILD}. ${bySetup}`, 'Last checked 14:05Z'], ['Open the download page', 'Check now']]);
  assert.deepEqual(row({ ...newer, inApp: false, failed: true })[0][0], `wayPoint 1.0.7 is out. It could not be put in from here. You have ${VERSION}. ${bySetup}`);
  assert.deepEqual(row({ ...newer, state: 'installing' }), [['Getting wayPoint 1.0.7. It closes and starts again by itself.'], []]);
  assert.deepEqual(row({ ...newer, state: 'ready' }), [['Version 1.0.7 is ready. Restart to update.'], ['Restart']]);
});

test('During a flight About says it can wait, with nothing to install', () => {
  assert.deepEqual(row(newer, { flying: true }), [['wayPoint 1.0.7 is out. It can wait until after the flight.', 'Last checked 14:05Z'], ['Check now']]);
  assert.deepEqual(row({ ...newer, state: 'ready' }, { flying: true }), [['Version 1.0.7 is ready. It can wait until after the flight.'], []]);
});

test('A phone has nothing to press for the update', () => {
  assert.deepEqual(row(newer, { onDevice: true })[1], []);
});

test('The presses on About post once each, and a refusal is shown', async () => {
  const posted: string[] = [];
  const reason = 'wayPoint updates after the flight. Finish it, or end it on Fly, under More.';
  const { host, done } = about(newer, { press: async (what: string) => { posted.push(what); if (what === 'install') throw new Error(reason); } });
  const [install, check] = host.querySelectorAll('button');
  await act(async () => { check.click(); });
  await act(async () => { install.click(); });
  assert.deepEqual(posted, ['check', 'install']);
  assert.equal(host.querySelector('.wp-field__error')?.textContent, reason);
  assert.ok(!install.disabled);
  done();
});

test('The prompt on Fly: what is out, one filled button and Later; none in a flight or once closed', async () => {
  const posted: string[] = [];
  const opened: unknown[] = [];
  const before = globalThis.window.open;
  globalThis.window.open = ((...what: unknown[]) => { opened.push(what[0]); return null; }) as never;
  const Prompt = ({ snapshot }: { snapshot: Snapshot }) => createElement(Banner, { banners: useUpdatePrompt(snapshot, (async (what: string) => { posted.push(what); }) as never) });
  const prompt = (update: UpdateView, flight: Snapshot['flight'] = null) => drawn(createElement(Prompt as never, { snapshot: { ...load('sim-off'), update, flight } }));
  const said = (host: Element) => ['.wp-banner__title', '.wp-banner__body', '.wp-button--primary', '.wp-button--ghost'].map((c) => host.querySelector(c)?.textContent);

  const inApp = prompt(newer);
  assert.deepEqual(said(inApp.host), ['wayPoint 1.0.7 is out', `You have ${VERSION}.`, 'Update and restart', 'Later']);
  for (const b of inApp.host.querySelectorAll('button')) await act(async () => { b.click(); });
  assert.deepEqual(posted, ['install', 'later']);
  inApp.done();

  const page = prompt(rebuilt);
  assert.deepEqual(said(page.host), [`A newer build of wayPoint ${VERSION} is out: build ${BUILD + 1}`, `You have build ${BUILD}. ${bySetup}`, 'Open the download page', 'Later']);
  await act(async () => { page.host.querySelector('button')!.click(); });
  assert.deepEqual(opened, [`${REPO}/releases/latest`]);
  assert.deepEqual(posted, ['install', 'later']);
  page.done();

  for (const quiet of [prompt({ ...newer, prompt: false }), prompt(newer, load('vatsim-connect').flight), prompt({ ...none, state: 'latest' }), prompt({ ...newer, state: 'ready' })]) {
    assert.equal(quiet.host.textContent, '');
    quiet.done();
  }
  globalThis.window.open = before;
});

test('About says the version and its build', () => {
  const { host, done } = about(undefined);
  assert.match(host.querySelector('.wp-about__version')!.textContent!, /^Version \d+\.\d+\.\d+ · build [1-9]\d* · MIT licence$/);
  done();
});

test('The header place line adds a newer version quietly', () => {
  const said = (update: UpdateView | undefined) => {
    const { host, done } = drawn(createElement(StartHeader, { now: '2026-01-10T10:01:00Z', place: 'settings', update }));
    const words = host.querySelector('.wp-place__update')?.textContent ?? null;
    done();
    return words;
  };
  assert.equal(said(newer), 'wayPoint 1.0.7 is out');
  assert.equal(said(rebuilt), `Build ${BUILD + 1} is out`);
  assert.equal(said({ ...newer, state: 'ready' }), 'Version 1.0.7 is ready');
  for (const quiet of [{ ...newer, prompt: false }, none, undefined]) assert.equal(said(quiet), null);
});
