// Settings, Plugins: the groups, the rows and what is in them come from the catalogue, in its order. Opening it, a row or a link
// in it reads and posts nothing but the catalogue itself; no plugin is named here.
import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import type { SetupPost } from '../answer.ts';
import { stepOf } from '../pluginNotes.ts';
import type { Plugin, PluginCatalogue, PluginRoute, SessionSite, SessionState, SetupView } from '../state.ts';
import { usePlugins } from '../usePlugins.ts';
import { Icon } from './Icon.tsx';
import type { PluginPage } from './PluginField.tsx';
import { nameId, panelId, PluginRow } from './PluginRow.tsx';
import { Reading } from './Reading.tsx';

/** The titles of the groups the core can name. One without a title here is drawn without. */
const titles: Record<string, { title: string; sub?: string }> = {
  networks: { title: 'Networks', sub: 'The online services wayPoint works with.' },
  apps: { title: 'Apps on this PC', sub: 'On, wayPoint uses the app. Whether wayPoint starts and closes it is in Flows.' },
  aircraft: { title: 'Aircraft' },
};

/** The groups in the order their first plugin stands in. */
function groupsOf(plugins: Plugin[]) {
  const groups = new Map<string, Plugin[]>();
  for (const p of plugins) groups.set(p.group ?? '', [...groups.get(p.group ?? '') ?? [], p]);
  return [...groups];
}

export function PluginsPage({ get, sessions, lost, setup, arrival, onArrived, signIn, toFlows, under }: {
  get: () => Promise<PluginCatalogue>;
  sessions?: Partial<Record<SessionSite, SessionState>>; lost: boolean;
  setup: { view: SetupView | null; busy: boolean; problem: string | null; post: (...what: SetupPost) => Promise<SetupView | null>; postTelling: (refused: (words: string) => void, ...what: SetupPost) => Promise<SetupView | null> };
  /** A row to open and take the focus to: a press elsewhere that leads straight to it. */
  arrival?: { plugin?: string; refused?: boolean } | null; onArrived: () => void;
  signIn: (site: SessionSite) => void;
  /** Goes to Flows, to this plugin's line where it has one. */
  toFlows: (plugin: string) => void;
  under: Record<string, ReactNode>;
}) {
  const { view, busy } = setup;
  const { plugins, problem, read } = usePlugins(get, JSON.stringify([sessions, lost]));
  // One row is open at a time. Only the page knows which: opening and shutting post nothing.
  const [open, setOpen] = useState<string | null>(null);
  const [refused, setRefused] = useState<string | null>(null);
  const focus = useRef<{ plugin: string; key?: boolean } | null>(null);
  const goTo = (plugin: string, key?: boolean) => {
    setOpen(plugin);
    setRefused(key ? plugin : null);
    focus.current = { plugin, key };
  };
  useEffect(() => {
    if (!arrival?.plugin || !plugins || !view) return;
    onArrived();
    if (plugins.some((p) => p.id === arrival.plugin)) goTo(arrival.plugin, arrival.refused);
  });
  useLayoutEffect(() => {
    if (!focus.current || !plugins) return;
    const { plugin, key } = focus.current;
    focus.current = null;
    const to = (key && document.getElementById(panelId(plugin))?.querySelector<HTMLElement>('input[type="password"]')) || document.getElementById(nameId(plugin));
    to?.focus();
  });

  if (!plugins || !view) {
    return problem && !setup.problem ? <p className="wp-field__error" role="alert"><Icon name="mismatch" />{problem}</p> : setup.problem ? null : <Reading id="setup" />;
  }
  const page: PluginPage = {
    view, busy, lost, sessions, signIn, under,
    save: async (route: PluginRoute, value, told) => {
      const step = stepOf(route);
      if (!step) return false;
      // Not `route.with`: the tablet check takes it for the method of a list, which that browser has not.
      const { with: always, field } = route;
      const body = { ...always, ...(value !== null && field ? { [field]: value } : {}) };
      const what = (Object.keys(body).length > 0 ? [step, body] : [step]) as SetupPost;
      const next = await (told ? setup.postTelling(told, ...what) : setup.post(...what));
      // The row changes in one go: what was typed stays until the saved value is there.
      await read();
      return next !== null;
    },
    follow: (link, from) => {
      if (link === 'flows') return () => toFlows(from.id);
      const to = link.startsWith('plugins/') && plugins.find((p) => p.id === link.slice('plugins/'.length));
      return to ? () => goTo(to.id) : null;
    },
  };
  const tick = async (plugin: Plugin, on: boolean) => {
    // The route takes the whole list: every other program goes back as it is.
    await setup.post('tools', { ticked: view.tools.filter((t) => (t.id === plugin.id ? on : t.ticked)).map((t) => t.id) });
    await read();
  };
  return (
    <>
      {groupsOf(plugins).map(([group, rows]) => {
        const words = Object.prototype.hasOwnProperty.call(titles, group) ? titles[group] : null;
        return (
          <section className="wp-conn-group" key={group} aria-labelledby={words ? `plugins-${group}` : undefined} aria-label={words ? undefined : 'Other plugins'}>
            {words && (
              <div className="wp-conn-group__head">
                <h3 className="wp-conn-group__title" id={`plugins-${group}`}>{words.title}</h3>
                {words.sub && <p className="wp-conn-group__sub">{words.sub}</p>}
              </div>
            )}
            <ul className="wp-flow-steps wp-flow-steps--lines wp-flow-steps--plain">
              {rows.map((plugin) => (
                <PluginRow key={plugin.id} plugin={plugin} page={page} open={open === plugin.id} refused={refused === plugin.id} onSaved={() => setRefused(null)}
                  tick={(on) => void tick(plugin, on)}
                  toggle={() => {
                    setRefused(null);
                    setOpen(open === plugin.id ? null : plugin.id);
                    // What changed elsewhere since: read again, never written.
                    if (open !== plugin.id) void read();
                  }} />
              ))}
            </ul>
          </section>
        );
      })}
    </>
  );
}
