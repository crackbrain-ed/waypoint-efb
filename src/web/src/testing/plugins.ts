// The catalogue a test's core answers with (GET /api/plugins): the one its pin holds, with the values the setup view says.
import { readFileSync } from 'node:fs';
import type { Plugin, PluginCatalogue, PluginSetting, SetupView, Snapshot } from '../state.ts';

const pinned = readFileSync(new URL('../../../../tests/fixtures/pin/catalogue-on.json', import.meta.url), 'utf8');
/** The pinned catalogue as it is: every setting a plugin has, with the routes and what may be changed on the PC. */
export const catalogue = (): PluginCatalogue => JSON.parse(pinned);

/** The routes only the PC may use. */
export const pcOnly = ['/api/setup/fr24', '/api/setup/fr24/remove'];

/** What the core says of this setup and these sessions, by its own rules (WayPoint.Core/Plugins/PluginCatalogue.cs). */
export function catalogueFor(view: SetupView, sessions?: Snapshot['sessions'], onDevice = false): PluginCatalogue {
  const saved: Record<string, unknown> = {
    'vamsys site': view.airlineSite, 'vamsys bookForMe': view.bookForMe === true, 'simbrief identity': view.identifier, 'simbrief browser': view.simBriefInBrowser === true,
    'simbrief makePlan': view.makePlan === true, 'vatsim id': view.vatsimId, 'vatsim fileForMe': view.fileForMe === true, 'vpilot connectForMe': view.vPilot.on,
    'pegasus handle': view.pegasus.on, 'pegasus submit': view.pegasus.submit, 'fr24 ceiling': view.realWorld?.ceiling ?? 2000, 'fr24 key': view.realWorld?.hasKey ? 'set' : 'not set',
  };
  const setting = (plugin: Plugin, s: PluginSetting): PluginSetting => {
    const name = `${plugin.id} ${s.key}`;
    const { value: _, ending: __, remove, ...rest } = s;
    const value = saved[name];
    return {
      ...rest,
      ...(name in saved && value !== null ? { value: value as string } : {}),
      ...(s.kind === 'signIn' && sessions?.[plugin.id as 'vatsim'] ? { session: sessions[plugin.id as 'vatsim'] } : {}),
      ...(s.kind === 'secret' && view.realWorld?.hasKey ? { ending: view.realWorld.last4 ?? undefined, remove } : {}),
      ...(s.canChange && onDevice && pcOnly.includes(s.save?.route ?? '') ? { canChange: false } : {}),
    };
  };
  return {
    plugins: catalogue().plugins.map((plugin) => {
      const settings = plugin.settings?.map((s) => setting(plugin, s));
      const tool = plugin.ticked === undefined ? undefined : view.tools.find((t) => t.id === plugin.id) ?? { found: false, ticked: false };
      const state = tool && !tool.found ? 'notFound' : tool && !tool.ticked ? 'off'
        : settings?.some((s) => (s.kind === 'account' && s.value === undefined) || s.value === 'not set') ? 'notSetUp'
        : settings?.some((s) => s.session === 'signedOut') ? 'signInNeeded' : 'on';
      return { ...plugin, state, ...(settings ? { settings } : {}), ...(tool ? { ticked: tool.ticked } : {}) };
    }),
  };
}
