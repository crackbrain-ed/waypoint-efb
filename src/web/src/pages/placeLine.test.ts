// The line under the name of a place: there while "Show tips" is on, and gone with it, also while the page is open.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, window, type Page } from '../testing/dom.ts';
import { openFlowsPage } from '../testing/flowsLine.ts';
import { flowsViews } from '../testing/flowsViews.ts';
import { openLogbook } from '../testing/logbook.ts';
import { logbookViews } from '../testing/logbookViews.ts';
import { openSettings } from '../testing/settings.ts';
import { settingsViews } from '../testing/settingsViews.ts';
import type { Snapshot } from '../state.ts';
import { places } from '../tips.ts';

Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
after(() => { window.close(); return close(); });
const look = (showTips: boolean) => ({ panelOpacity: 100, showTips, reduceMotion: false });
const lines = (page: Page) => page.all('[data-v="tips"]').map((e) => e.textContent);

const pages: Record<'flows' | 'logbook', (more: Partial<Snapshot>) => Promise<{ page: Page; told: Snapshot; end: () => void }>> = {
  flows: async (more) => { const v = flowsViews.line(); Object.assign(v.snapshot, more); return { ...await openFlowsPage(v), told: v.snapshot }; },
  logbook: async (more) => { const v = logbookViews.flights(); v.told = { ...v.told, ...more }; return { ...await openLogbook(v), told: v.told }; },
};

test('Settings has no such line: its list names what is in it', async () => {
  const { snapshot, view, catalogue } = settingsViews.top(), { page, end } = await openSettings({ snapshot: { ...snapshot, look: look(true) }, holds: { view, catalogue, reads: [] } });
  assert.deepEqual(lines(page), []);
  end();
});

for (const [place, open] of Object.entries(pages) as [keyof typeof pages, typeof pages.flows][]) {
  test(`${place}: one line right after the page's name, once, and none with tips off`, async () => {
    const { page, told, end } = await open({ look: look(true) });
    assert.deepEqual(lines(page), [places[place].line]);
    assert.ok(page.find('main > h1').nextElementSibling === page.find('[data-v="tips"]'), 'it is read right after the name');
    act(() => page.update({ ...told, look: look(false) }));
    assert.deepEqual(lines(page), [], 'no line stands with tips off');
    assert.ok(!page.app.textContent!.includes(places[place].line));
    act(() => page.update({ ...told, look: look(true) }));
    assert.deepEqual(lines(page), [places[place].line]);
    end();
    const off = await open({ look: look(false) });
    assert.deepEqual(lines(off.page), []);
    off.end();
    const untold = await open({ look: undefined });
    assert.deepEqual(lines(untold.page), [places[place].line], 'on, as it is at first');
    untold.end();
  });
}
