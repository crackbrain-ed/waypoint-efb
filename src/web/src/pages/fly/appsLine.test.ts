// The line about newer versions of the apps, over the page before a flight: which flow it goes by, what its two presses do, and that a name is text.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { AppUpdates, Snapshot } from '../../state.ts';
import { before, beforeViews, withApps, type BeforeView } from '../../testing/beforeViews.ts';
import { act, close, document, source } from '../../testing/dom.ts';
import { openFlowsPage, row, step } from '../../testing/flowsLine.ts';
import { flowsViews, newer, versions } from '../../testing/flowsViews.ts';
import { load } from '../../testing/snapshots.ts';
import { openBefore } from '../../testing/openBefore.ts';
import { closing, refused } from '../../testing/standingViews.ts';
import { tick, until } from '../../testing/line.ts';

after(close);
const { ADMINISTRATORS } = await source('/src/stage/flows.ts') as typeof import('../../stage/flows.ts');
/** What a failed test leaves open would hold the whole run. */
const ends: (() => void)[] = [];
afterEach(() => ends.splice(0).forEach((end) => end()));
const booked = { to: 'XEXB', row: { to: 'XEXB', callsign: 'XAMPLE1', departs: '10:03' }, registration: 'XX-AAA' };
const out = (id: string, name: string, told = false) => ({ id, name, installed: '1.0', newest: '1.1', told });
const view = (appUpdates?: AppUpdates): BeforeView => withApps(before('vamsysVatsim', booked), { appUpdates });
const open = async (v: BeforeView) => { const b = await openBefore(v); ends.push(b.end); return b; };
const said = () => [...document.querySelectorAll('.wl-banner [role="status"]')].map((e) => e.textContent);
const net = async (b: Awaited<ReturnType<typeof open>>, name: string) => {
  b.page.click(b.page.all<HTMLElement>('[data-v="pre.net"] [role="radio"], [data-v="pre.net"] button, [data-v="pre.net"] input').find((e) => (e.closest('label') ?? e).textContent!.includes(name))!);
  await tick();
};

test('P1-R5: the line goes by the flow chosen on Fly, changes with it at once, and stays away after "Not now" for that flow alone', async () => {
  const flows = { vamsysVatsim: ['a', 'b'], vamsysOffline: ['b', 'c'] }, updates = (...told: string[]): AppUpdates => ({ flows, apps: [out('c', 'Example Charts'), out('b', 'Example Weather', told.includes('b')), out('a', 'Example Tracker', told.includes('a'))] });
  const first = view(updates()), b = await open(first), asked = b.asked().length;
  assert.deepEqual(said(), ['Newer versions are out: Example Tracker 1.1 and Example Weather 1.1.']);
  await net(b, 'Offline');
  assert.deepEqual(said(), ['Newer versions are out: Example Weather 1.1 and Example Charts 1.1.']);
  await net(b, 'VATSIM');
  assert.deepEqual(said(), ['Newer versions are out: Example Tracker 1.1 and Example Weather 1.1.']);
  assert.equal(b.asked().length, asked, 'nothing is sent for it');
  b.page.click(b.of('fly.apps.later'));
  await tick();
  assert.deepEqual(b.sent.at(-1)!.url, '/api/apps/updates/later');
  assert.deepEqual(b.sent.at(-1)!.body, { scenario: 'vamsysVatsim' });
  b.page.update({ ...first.snapshot, appUpdates: updates('a', 'b') } as Snapshot);
  assert.deepEqual(said(), []);
  await net(b, 'Offline');
  assert.deepEqual(said(), ['Example Charts 1.1 is out. You have 1.0.']);
});

test('P1-R2: once a flight is open the line is gone, also where the core still names the apps', async () => {
  const flows = { vamsysVatsim: ['a'] }, b = await open(view({ flows, apps: [out('a', 'Example Tracker')] }));
  assert.equal(said().length, 1);
  for (const name of ['vatsim-ready', 'vatsim-cruise'] as const) {
    b.page.update({ ...load(name), appUpdates: { flows, apps: [out('a', 'Example Tracker')] } } as Snapshot);
    await tick();
    assert.equal(document.querySelectorAll('[data-v="apps.line"]').length, 0, name);
  }
});

test('the line never changes what Dispatch sends', async () => {
  const sends = async (v: BeforeView) => { const b = await openBefore(v); b.page.click(b.of('fly.dispatch')); await tick(); const starts = b.starts(); b.end(); return starts; };
  const without = await sends(view());
  assert.equal(without.length, 1);
  assert.deepEqual(await sends(beforeViews.apps()), without);
});

test('P1-R3: a name and a version are text', async () => {
  const bad = '<img src=x onerror=alert(1)><script>alert(1)</script>';
  await open(view({ flows: { vamsysVatsim: ['a'] }, apps: [{ ...out('a', bad), newest: '<b>2</b>' }] }));
  assert.deepEqual(said(), [`${bad} <b>2</b> is out. You have 1.0.`]);
  assert.equal(document.querySelectorAll('.wl-banner img, .wl-banner script, .wl-banner b').length, 0);
});

test('"Show the setting" goes to its row and sends nothing', async () => {
  const told = flowsViews.line();
  Object.assign(told.snapshot, { flight: null, ...closing('left', refused) });
  const { page, sent, end } = await openFlowsPage(told);
  ends.push(end);
  page.click(page.button('Fly'));
  await until(() => page.all('[data-press="close.setting"]').length);
  const before = sent.length;
  page.click(page.find('[data-press="close.setting"]'));
  await until(() => document.activeElement?.id === ADMINISTRATORS);
  assert.equal(document.activeElement!.id, ADMINISTRATORS);
  assert.equal(page.find('[data-press="flows.closing.administrator"]').getAttribute('aria-checked'), 'false');
  assert.deepEqual(sent.slice(before).map((s) => s.url), []);
});

test('"Show the setting" about a damaged file goes to the very switch in Flows, and to none where this flow does not have it', async () => {
  for (const [row, at] of [['closeAdministrators', `#${ADMINISTRATORS}`], ['close', '#flow-closing'], ['start', '[data-step="start"] [data-press="flows.switch"]'], ['book', '[data-step="book"] [data-press="flows.switch"]'], ['handle', '#flow-report-handle'], ['makePlan', null]] as const) {
    const told = flowsViews.line();
    Object.assign(told.snapshot, { flight: null, leftOff: [{ name: 'Example switch', section: 'flows', row }] });
    const { page, sent, end } = await openFlowsPage(told);
    ends.push(end);
    page.click(page.button('Fly'));
    await until(() => page.all('[data-press="set.leftOff.show"]').length);
    const before = sent.length;
    page.click(page.find('[data-press="set.leftOff.show"]'));
    await until(() => page.all('[data-press="flows.closing"], .wl-step-list__step').length);
    await act(async () => {});
    assert.ok(at ? document.activeElement === document.querySelector(at) : !document.activeElement!.closest('.wl-page-flows [role="switch"], .wl-step-list'), row);
    assert.deepEqual(sent.slice(before).map((s) => s.url), [], row);
    ends.pop()!();
  }
});

test('"Show in Flows" opens the first named app in "Start your apps" of that flow, also one with a step of its own', async () => {
  for (const [id, name] of [['x-1', 'Example Moving Map'], ['chat', 'Example Client']] as const) {
    const told = flowsViews.line();
    versions(told.view, { [id]: newer('1.0', '1.1', 'https://example.com/app') });
    Object.assign(told.snapshot, { flight: null, appUpdates: { flows: { [told.scenario]: [id, 'wx'], justFly: [] }, apps: [out('wx', 'Example Weather'), out(id, name)] } });
    const { page, sent, end } = await openFlowsPage(told);
    ends.push(end);
    page.click(page.button('Fly'));
    await until(() => page.all('[data-press="fly.apps.show"]').length);
    const before = sent.length;
    page.click(page.find('[data-press="fly.apps.show"]'));
    await until(() => document.activeElement?.matches(`[data-opens="${id}"]`));
    assert.ok(document.activeElement!.matches(`[data-opens="${id}"]`), `${id}: the focus is at its row`);
    assert.equal(step(page, 'start').querySelector(':scope > [aria-expanded]')!.getAttribute('aria-expanded'), 'true');
    assert.equal(row(page, name).querySelector('[data-opens]')!.getAttribute('aria-expanded'), 'true');
    assert.match(row(page, name).querySelector('.wl-app-rows__more')!.textContent!, /Version1\.01\.1 is out\. wayPoint does not install it\./);
    assert.deepEqual(sent.slice(before).map((s) => s.url), []);
    ends.pop();
    end();
  }
});
