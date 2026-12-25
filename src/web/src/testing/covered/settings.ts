// The other groups of Settings for the check of the maps: each state that has a press of its own, on the PC and on a phone.
import type { UpdateView } from '../../state.ts';
import type { Scene } from '../coverage.ts';
import { document } from '../dom.ts';
import { openSettings, tick } from '../settings.ts';
import { backupNow, others, phoneOn, resetNow, FIX, type Others } from '../settingsOthers.ts';
import { settingsViews } from '../settingsViews.ts';

const two = [{ address: '192.168.0.20', name: 'Wi-Fi', preferred: true }, { address: '192.168.0.21', name: 'Ethernet', preferred: false }];
const failed = (): Response => Response.json({ error: { code: 'x', message: 'The file is locked.' } }, { status: 500 });
const update: UpdateView = { state: 'newer', version: '1.0.15', build: 1, newBuild: false, inApp: true, prompt: true, failed: false, checkedAt: '2026-01-02T10:00:00Z', couldNotCheck: false };
const states: Record<string, Partial<Others>> = {
  'with a PIN': { pin: { pinSet: true, lockAfterMinutes: 15 }, phone: phoneOn({ addresses: two, firewall: 'cant-tell', fix: FIX }), tablet: { state: 'added', wanted: true, unsure: false }, backup: backupNow({ state: 'making' }) },
  'a backup that failed': { backup: backupNow({ notice: { state: 'failed', why: 'noRoom', flight: 'XAMPLE1' } }), tablet: { state: 'notFound', wanted: true, unsure: false } },
  'a damaged file': { backup: backupNow({ notice: { state: 'damaged', at: '2026-01-02T10:00:00Z', flights: 12 } }), reset: resetNow(false) },
};

export default async function settings(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, more] of [...Object.entries(states), ['not read', null] as const]) {
    const { snapshot, view, catalogue } = settingsViews.top(), here = others(more ?? {});
    const fails = more ? undefined : { phone: failed(), pin: failed(), backup: failed(), tablet: failed(), reset: failed() };
    const { page, press, end } = await openSettings({ snapshot: { ...snapshot, update }, holds: { view, catalogue, reads: [], others: here, fails }, lock: { here: place, pinSet: here.pin.pinSet } });
    const add = (what: string) => scenes.push({ name: `Settings, ${name}${what}, on ${place}`, place, markup: document.body.innerHTML });
    add('');
    if (place === 'pc' && here.pin.pinSet) for (const text of ['Change', 'Remove']) { await press('pin', 'set.pin.open', text); add(`, ${text}`); }
    if (place === 'pc' && name === 'a backup that failed') {
      await press('reset-everything', 'set.reset.open');
      add(', the question of the reset');
      page.click([...document.querySelectorAll<HTMLElement>('.wl-dialog button')].find((b) => b.textContent === 'Keep everything')!);
      await tick();
    }
    end();
  }
  return scenes;
}
