// Flows in the sim's tablet: another screen of this PC, also where the core takes it for the PC. The apps are read there and set on the PC.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';

process.env.WAYPOINT_PAGE = 'tablet';
const { close } = await import('../../testing/dom.ts');
const { openFlowsPage, step } = await import('../../testing/flowsLine.ts');
const { flowsViews } = await import('../../testing/flowsViews.ts');
after(close);

test('risk 3: the tablet has no press for an app, no way to add one and no link, and says where', async () => {
  const { page, press, sent, end } = await openFlowsPage(flowsViews.apps());
  for (const id of page.all('[data-opens]').map((a) => a.dataset.opens!)) {
    await press(`[data-opens="${id}"]`);
    assert.equal(step(page, 'start').querySelectorAll('[role="switch"], [data-press^="flows.app."]:not([data-press="flows.app.open"]), [data-press^="flows.add"], [data-press="flows.move"], [data-press="flows.scan"], a').length, 0, id);
  }
  assert.match(step(page, 'start').textContent!, /are set on the PC\./);
  assert.deepEqual(sent, []);
  end();
});

test('risk S0.2-R1: the tablet has no way to choose a program on the PC, with the step of the apps shut and open', async () => {
  const { page, press, end } = await openFlowsPage(flowsViews.line());
  for (const open of ['false', 'true']) {
    assert.equal(page.find('[data-step="start"] > [aria-expanded]').getAttribute('aria-expanded'), open);
    assert.equal(page.all('[data-press^="flows.add"], [data-press="flows.scan"]').length, 0);
    if (open === 'false') await press('[data-step="start"] > [aria-expanded]');
  }
  end();
});

test('risk P2-R2: the tablet has the word on the row, and no link and no "Not this version", opened or not', async () => {
  const { page, press, sent, end } = await openFlowsPage({ ...flowsViews.version(), app: undefined });
  for (const id of ['', ...page.all('[data-opens]').map((a) => a.dataset.opens!)]) {
    if (id) await press(`[data-opens="${id}"]`);
    assert.equal(page.all('[data-press="flows.app.skip"], [data-press="flows.app.page"], .wl-page-flows a').length, 0, id);
    assert.doesNotMatch(step(page, 'start').textContent!, /Not this version|does not install|'s page/);
  }
  assert.deepEqual(page.all('.wl-app-rows__name .wl-app-rows__state').map((e) => e.textContent), ['4.1.4 is out', '3.12.2 is out', '1.20.1 is out']);
  assert.deepEqual(sent, []);
  end();
});

test('risk H2-R2: the tablet has no field for the project of an app, opened or not', async () => {
  const { page, press, sent, end } = await openFlowsPage({ ...flowsViews.project(), app: undefined });
  for (const id of ['', ...page.all('[data-opens]').map((a) => a.dataset.opens!)]) {
    if (id) await press(`[data-opens="${id}"]`);
    assert.equal(page.all('[data-press="flows.app.project"], .wl-page-flows input').length, 0, id);
    assert.doesNotMatch(step(page, 'start').textContent!, /GitHub|example\/moving-map/);
  }
  assert.deepEqual(sent, []);
  end();
});
