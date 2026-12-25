// Flows for the check of the maps, on the PC and on a phone: each view, each app open, and what the page asks.
import type { Scene } from '../coverage.ts';
import { document } from '../dom.ts';
import { dialog, openFlowsPage, tick } from '../flowsLine.ts';
import { change, flowsSetup, flowsViews, type FlowsView } from '../flowsViews.ts';
import { load } from '../snapshots.ts';

/** Two weather apps, of which one is picked. */
export function twoWeathers(): FlowsView {
  const told = flowsViews.apps();
  told.view.apps!.groups[0].apps.push({ id: 'wx-2', name: 'Example Clouds', tool: false, on: false, moment: 'beforeSim', close: false, state: 'notRunning' });
  change(told.view, 'wx', { control: { kind: 'swap', on: true, enabled: true } });
  return told;
}
export default async function flows(): Promise<Scene[]> {
  const scenes: Scene[] = [], views: Record<string, () => FlowsView> = { ...flowsViews, 'two weather apps': twoWeathers, 'a flight that is open': () => ({ ...flowsViews.line(), snapshot: load('cruise') }) };
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(views)) {
    const told = view();
    // The dialog is opened below, with each of its tabs.
    if (told.found) continue;
    if (place === 'device' && !told.device) Object.assign(told, { device: true }, told.view.apps!.canChange = false);
    if (place === 'pc' && told.device) continue;
    const { page, sent, press, end } = await openFlowsPage(told, { gets: { '/api/apps/choices?from=running': () => new Response('', { status: 500 }), '/api/apps/choices?from=installed': () => ({ apps: [{ id: 'inst-1', name: 'Example Radar' }] }) } }), add = (what: string) => scenes.push({ name: `Flows, ${name}${what}, on ${place}`, place, markup: document.body.innerHTML });
    add('');
    for (const id of page.all('[data-press="flows.app.open"]').map((e) => e.dataset.opens!)) {
      if (page.find(`[data-opens="${id}"]`).getAttribute('aria-expanded') === 'false') await press(`[data-opens="${id}"]`);
      add(`, ${id} open`);
      const forget = page.all('[data-press="flows.app.forget"]')[0];
      if (forget) { page.click(forget); add(', the question'); page.click(dialog()!.querySelector('button')!); }
    }
    if (name === 'apps' && place === 'pc') {
      await press('[data-press="flows.add.open"]');
      add(', add an app');
      page.click(dialog()!.querySelector<HTMLElement>('[value="browse"]')!);
      add(', browse');
      page.click(dialog()!.querySelector<HTMLElement>('[value="running"]')!);
      await tick();
      add(', what runs could not be read');
      page.click(dialog()!.querySelector<HTMLElement>('[data-press="flows.add.close"]')!);
      await press('[data-press="flows.scan"]');
      add(', looking');
      await sent.at(-1)!.answer(flowsSetup());
      await tick();
    }
    end();
  }
  return scenes;
}
