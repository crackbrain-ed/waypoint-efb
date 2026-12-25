// Settings, Plugins: the groups, the rows and what is in them come from the catalogue, in its order. Opening it, a row or a link
// in it saves nothing: it reads the catalogue, and asks what the notes of a row's own fields ask. No plugin is named here.
import { useContext, useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import { ownFolder, postPlugin, type SetupPost } from '../answer.ts';
import { looksOf, stepOf } from '../pluginNotes.ts';
import type { Plugin, PluginCatalogue, PluginRoute, SessionSite, SessionState, SetupView } from '../state.ts';
import { usePlugins } from '../usePlugins.ts';
import { Icon } from './Icon.tsx';
import { KeptKeys } from './KeptKeys.tsx';
import { LockContext } from './LockButton.tsx';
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
  setup: { view: SetupView | null; busy: boolean; problem: string | null; post: (...what: SetupPost) => Promise<SetupView | null>; postTelling: (refused: (words: string) => void, ...what: SetupPost) => Promise<SetupView | null>;
    /** Reads the setup again, after a change that did not go through `post`. */
    again: () => Promise<void> };
  /** A row to open and take the focus to: a press elsewhere that leads straight to it. */
  arrival?: { plugin?: string; refused?: boolean } | null; onArrived: () => void;
  signIn: (site: SessionSite) => void;
  /** Goes to Flows, to this plugin's line where it has one. */
  toFlows: (plugin: string) => void;
  under: Record<string, ReactNode>;
}) {
  const { view, busy } = setup;
  const { plugins, kept, problem, read } = usePlugins(get, JSON.stringify(sessions ?? null), lost);
  // The pilot's own aircraft profiles: their switches and their folder, on the PC only.
  const onDevice = useContext(LockContext).here === 'device';
  const [own, setOwn] = useState<{ busy: boolean; problem?: string; at?: string }>({ busy: false });
  /** `at`: the group whose foot says why it was refused. */
  const press = async (route: string, body: Record<string, unknown>, at = 'aircraft') => {
    setOwn({ busy: true });
    const problem = await postPlugin(route, body).then(() => undefined, (e: Error) => e.message);
    await read();
    setOwn({ busy: false, problem, at });
  };
  // One row is open at a time. Only the page knows which: opening and shutting post nothing.
  const [open, setOpen] = useState<string | null>(null);
  const [refused, setRefused] = useState<string | null>(null);
  const focus = useRef<{ plugin: string; key?: boolean } | null>(null);
  const show = (plugin: Plugin) => {
    setOpen(plugin.id);
    for (const look of looksOf(plugin.settings)) void setup.post(...look);
  };
  const goTo = (plugin: string, key?: boolean) => {
    const row = plugins!.find((p) => p.id === plugin);
    if (row && open !== plugin) show(row);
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

  // Read once, and not again since: what the rows said then is not today's, so they say they can't tell.
  const stale = !!plugins && problem !== null;
  const unread = problem !== null && (
    <div className="wp-conn__more">
      <p className="wp-field__error" role="alert"><Icon name="mismatch" />{stale ? `${problem.replace(/\.?$/, '.')} Until the plugins are read again, their rows can't tell.` : problem}</p>
      <button type="button" className="wp-button wp-button--sm" onClick={() => void read()}>Read again</button>
    </div>
  );
  if (!view) return setup.problem ? null : <Reading id="setup" />;
  if (!plugins) return unread || <Reading id="setup" />;
  const page: PluginPage = {
    view, busy: busy || own.busy, lost, sessions, signIn, under,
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
    if (plugin.use) {
      const { route, field, with: shown } = plugin.use;
      await press(route, { ...shown, [field!]: on }, plugin.group ?? '');
      // It is kept with the setup: the next change there goes by the setup as it is now.
      return plugin.yours ? undefined : setup.again();
    }
    // The route takes the whole list: every other program goes back as it is.
    await setup.post('tools', { ticked: view.tools.filter((t) => (t.id === plugin.id ? on : t.ticked)).map((t) => t.id) });
    await read();
  };
  return (
    <>
      {unread || (plugins.length === 0 && <p className="wp-conn__quiet">wayPoint has no plugins to show.</p>)}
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
                <PluginRow key={plugin.id} plugin={plugin} page={page} stale={stale} open={open === plugin.id} refused={refused === plugin.id} onSaved={() => setRefused(null)}
                  tick={(on) => void tick(plugin, on)}
                  toggle={() => {
                    setRefused(null);
                    if (open === plugin.id) return setOpen(null);
                    show(plugin);
                    // What changed elsewhere since: read again, never written.
                    void read();
                  }} />
              ))}
            </ul>
            {group === 'aircraft' && !stale && <>
              <div className="wp-flow-foot">
                <p>Your own profiles are files in one folder.{onDevice && ' Change this on the PC.'}</p>
                {!onDevice && <button type="button" className="wp-button wp-button--sm" disabled={own.busy} onClick={() => void press(ownFolder, { key: 'open' })}>Open the folder</button>}
                <button type="button" className="wp-button wp-button--sm" onClick={() => { setOwn({ busy: false }); void read(); }}>Read again</button>
              </div>
            </>}
            {!stale && own.problem && own.at === group && <p className="wp-field__error" role="alert"><Icon name="mismatch" />{own.problem}</p>}
          </section>
        );
      })}
      {!stale && kept && <KeptKeys kept={kept} page={page} />}
    </>
  );
}
