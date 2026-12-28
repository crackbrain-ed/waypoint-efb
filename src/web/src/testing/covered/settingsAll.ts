// Settings with every row open, its two questions, and the settings that could not be read.
import type { Snapshot } from '../../state.ts';
import type { Scene } from '../coverage.ts';
import { document } from '../dom.ts';
import { allOpen, openSettings, tick } from '../settings.ts';
import { settingsViews } from '../settingsViews.ts';

export default async function settingsAll(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) {
    const { snapshot, view, catalogue } = settingsViews[place === 'pc' ? 'accounts' : 'device']();
    snapshot.lists = { version: 'v1', at: 'read', airline: { name: 'Example Air', list: [{ id: '1', name: 'Example Air', prefix: 'XEA', current: true }, { id: '2', name: 'Example Wings', prefix: 'XWN', current: false }], switch: { at: 'chooseInWindow' } } } as unknown as Snapshot['lists'];
    const real = catalogue.plugins.find((p) => p.id === 'real')!;
    if (place === 'pc') Object.assign(real.settings![0], { value: 'set', ending: '1234', remove: { route: '/api/setup/fr24/remove' } });
    view.realWorld = { hasKey: true, last4: '1234', ceiling: 2000 } as typeof view.realWorld;
    const { page, sent, press, type, end } = await openSettings({ snapshot, holds: { view, catalogue, reads: [] }, lock: { here: place } });
    await allOpen(page);
    const add = (name: string) => scenes.push({ name: `Settings on ${place}, ${name}`, place, markup: document.body.innerHTML });
    add('all open');
    if (place === 'pc') {
      await press('account-real-key-saved', 'acct.key.remove');
      add('a key to be taken away');
      page.click([...document.querySelectorAll<HTMLElement>('.wl-dialog button')].at(0)!);
    }
    type('account-live-id', '9000002');
    // The question of what was used is on its way, and the change waits for it.
    while (sent.length && sent.at(-1)!.url.endsWith('/usage')) await sent.pop()!.answer(view);
    await press('account-live-id', 'acct.save');
    await sent.at(-1)!.answer({ error: { code: 'history-question', message: 'Choose what happens to it.' } }, 409);
    await tick();
    add('the question of the history');
    page.click([...document.querySelectorAll<HTMLElement>('.wl-dialog button')].at(0)!);
    end();
  }
  const unread = await openSettings({ holds: { ...settingsViews.accounts(), reads: [], fails: { setup: Response.json({ error: { code: 'x', message: 'The file is locked.' } }, { status: 500 }) } } });
  scenes.push({ name: 'Settings that could not be read', place: 'pc', markup: unread.page.app.outerHTML });
  unread.end();
  return scenes;
}
