// The page of a flight for the check of the maps, on the PC and on a device, with every list one press away.
import type { Snapshot } from '../state.ts';
import type { Scene } from './coverage.ts';
import { document, media } from './dom.ts';
import { openLine } from './line.ts';

export async function lineScenes(flights: [string, unknown][]): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const [name, answer] of flights) for (const place of ['pc', 'device'] as const) {
    const { page, end } = await openLine(answer as Snapshot, { lock: { here: place } });
    if (page.all('.wl-app-shell').length) scenes.push({ name: `${name} on ${place}`, place, markup: page.app.outerHTML });
    // Each list one press away, beside its value and on a phone.
    for (const phone of [false, true]) {
      media.phone = phone;
      for (const wire of page.all('[data-press="more.value"]').map((e) => e.dataset.v)) {
        page.click(page.find(`[data-press="more.value"][data-v="${wire}"]`));
        scenes.push({ name: `${name} on ${place}, the list of ${wire}`, place, markup: document.querySelector(phone ? '.wl-bottom-sheet' : '.wl-popover')!.outerHTML });
        page.click(document.querySelector<HTMLElement>('.wl-scrim')!);
      }
    }
    // And of each stop of the line.
    media.phone = false;
    page.all('[data-press="more.stop"]').forEach((_, i) => {
      page.click(page.all('[data-press="more.stop"]')[i]);
      scenes.push({ name: `${name} on ${place}, a stop`, place, markup: document.querySelector('.wl-popover')!.outerHTML });
      page.click(document.querySelector<HTMLElement>('.wl-scrim')!);
    });
    // The list behind an airport's name, and the report as it was sent.
    page.click(page.find('[data-press="wx.more"]'));
    scenes.push({ name: `${name} on ${place}, the list of an airport`, place, markup: document.querySelector('.wl-popover')!.outerHTML });
    page.click(document.querySelector<HTMLElement>('.wl-scrim')!);
    if (page.all('[data-press="wx.side"][value="metar"]').length) {
      page.click(page.find('[data-press="wx.side"][value="metar"]'));
      scenes.push({ name: `${name} on ${place}, as it was sent`, place, markup: page.app.outerHTML });
      page.click(page.find('[data-press="wx.side"][value="brief"]'));
    }
    for (const opens of page.all('[data-press="net.menu"]').slice(0, 1)) {
      page.click(opens);
      scenes.push({ name: `${name} on ${place}, the menu of the online state`, place, markup: document.querySelector('.wl-popover')!.outerHTML });
      page.click(document.querySelector<HTMLElement>('.wl-scrim')!);
    }
    if (place === 'pc' && page.all('[data-press="away.leave"]').length) {
      page.click(page.button('Step away'));
      scenes.push({ name: `${name}, a press on its way`, place, markup: page.app.outerHTML });
    }
    end();
  }
  return scenes;
}
