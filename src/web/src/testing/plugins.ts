// The catalogue a test's core answers with (GET /api/plugins): the one its pin holds, with the values the setup view says.
import { readFileSync } from 'node:fs';
import { learn } from '../tools.ts';
import type { CatalogueHelp, CataloguePage, Plugin, PluginCatalogue, PluginSetting, SetupView, Snapshot } from '../state.ts';

const pinned = readFileSync(new URL('../../../../tests/fixtures/pin/catalogue-on.json', import.meta.url), 'utf8');
/** The pinned catalogue as it is: every setting a plugin has, with the routes and what may be changed on the PC. */
export const catalogue = (): PluginCatalogue => JSON.parse(pinned);

/** What the core answers today's page with beside it. Its own test (CataloguePageTests) holds the core to this file. */
const pageFile = readFileSync(new URL('../../../../tests/fixtures/page/catalogue-page.json', import.meta.url), 'utf8');
export const cataloguePage = (): CataloguePage => JSON.parse(pageFile);
/** Both, as the page reads them. */
export const wholeCatalogue = (): PluginCatalogue => ({ ...catalogue(), page: cataloguePage() });
/** Every "Where do I find it?" the plugins declare, by plugin. */
export const helps = (): Record<string, CatalogueHelp> => Object.fromEntries(cataloguePage().about.flatMap((a) => (a.help ? [[a.id, a.help]] : [])));
// A test of the page's own modules knows the tools as the page does once the core has said them.
learn(wholeCatalogue());

/** The routes only the PC may use. */
export const pcOnly = ['/api/setup/fr24', '/api/setup/fr24/remove'];

/** The pilot's own aircraft profiles as the core lists them: one off, one on and one that is not used. */
export function ownProfiles(onDevice = false): Plugin[] {
  const one = (id: string, name: string, version: string, state: 'on' | 'off'): Plugin => ({
    id, name, group: 'aircraft', icon: 'plane', tint: 'slate', benefit: `Types: ${name.split(' ')[1]}`, state, reason: null, yours: true,
    settings: [
      { key: 'reads', kind: 'info', label: 'Reads', words: "flap names; parking brake from the aircraft's own switch." },
      { key: 'counts', kind: 'info', label: 'Once switched on', words: 'the flap names count at once, the rest from the next start of the sim. No automatic step goes by it.' },
    ],
    ...(onDevice ? {} : { use: { route: `/api/plugins/${id}/settings`, field: 'value', with: { key: 'use', version } } }),
  });
  return [one('example-xtwn', 'Example XTWN', 'A1', 'off'), one('example-xjet', 'Example XJET', 'B2', 'on'),
    { id: 'yours.3', name: 'broken.json', group: 'aircraft', icon: 'plane', tint: 'slate', benefit: null, state: 'notUsed', reason: "It has a field wayPoint doesn't know.", yours: true }];
}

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
    page: cataloguePage(),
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
