// What a group of rows does: which rows are open, where a press goes, and what is asked before a key is taken away.
import { useContext, useEffect, useRef, useState, type ReactNode } from 'react';
import { ArrivalContext, PlacesContext } from '../../components/NavRail.tsx';
import { accountKey, airlineOf, asksUsage, hasAccount, secretKey } from '../../stage/accounts.ts';
import { pluginKey, tickedWith, useOf } from '../../stage/plugins.ts';
import type { Told } from '../../stage/settings.ts';
import type { PluginRoute } from '../../state.ts';
import { Button } from '../../ui/base/Button.tsx';
import { SettingRows, type SettingRowsProps } from '../../ui/form/SettingRows.tsx';
import { Dialog } from '../../ui/overlay/Dialog.tsx';
import { useOutside } from '../outside.tsx';
import type { GroupProps } from './group.ts';


type Args = Record<string, unknown>;
export interface Rows { told: Told | null; draw: (rows: SettingRowsProps['rows'], wires?: SettingRowsProps['wires']) => ReactNode; press: SettingRowsProps['onPress']; asked: ReactNode }

/** `mine`: whether this group has the row for a plugin somebody is led to. */
export function useRows({ page: { told: s, lost, place, actions }, held }: GroupProps, group: 'accounts' | 'plugins'): Rows {
  const { view, catalogue, problem, busy, said, done, kept } = held, go = useContext(PlacesContext), { opening, onOpened } = useContext(ArrivalContext);
  const [open, setOpen] = useState<ReadonlySet<string>>(new Set()), [refused, setRefused] = useState<string | null>(null), [asks, setAsks] = useState<{ key: string; args: Args } | null>(null);
  // The row takes the focus once it is there: it may open or come with the same change. `field`: a row under it whose field is to be filled.
  const [aim, focus] = useState<{ key: string; field?: string } | null>(null);
  useEffect(() => {
    if (aim) (document.getElementById(aim.field ?? '')?.closest('.wl-row')?.querySelector('input') ?? document.getElementById(aim.key))?.focus();
  }, [aim]);
  const looked = useRef<string | null>(null), keyOf = group === 'accounts' ? accountKey : pluginKey, send = actions.press, outside = useOutside(actions);
  const rows = catalogue?.plugins, ready = view !== null && rows !== undefined;

  // What was used is asked of the service once for each opening of its account. Nothing else goes out by itself.
  const usage = (plugin: string, key: string) => { if (asksUsage(rows?.find((p) => p.id === plugin))) void held.save(`${key}-usage`, ({ view: { version } }) => send('acct.key.usage', { version })); };
  const show = (plugin: string, newKey = false) => {
    const key = keyOf(plugin);
    if (group === 'accounts' && !open.has(key)) {
      setOpen((now) => new Set(now).add(key));
      usage(plugin, key);
    }
    focus({ key, field: newKey ? secretKey(rows?.find((p) => p.id === plugin)) : undefined });
  };
  // Someone is led here from another page: an account where the plugin has one, else its row in Plugins.
  useEffect(() => {
    const plugin = opening?.plugin, at = plugin && rows?.find((p) => p.id === plugin);
    if (!plugin) looked.current = null;
    if (!ready || !plugin || looked.current === plugin) return;
    if ((at && hasAccount(at) && !opening.switched ? 'accounts' : 'plugins') !== group) return;
    looked.current = plugin;
    if (opening.refused) setRefused(plugin);
    show(plugin, opening.refused);
    onOpened();
  });
  // A press of another row, in this group or the other one.
  const { led } = held;
  useEffect(() => { if (led?.group === group) show(led.plugin); }, [led]);

  const press: Rows['press'] = (key, id, args, value) => {
    const plugin = args.plugin as string, route = args.save as PluginRoute;
    switch (id) {
      case 'acct.open': case 'acct.where': case 'plg.details': {
        const at = args.key as string, opens = !open.has(at);
        setOpen((now) => { const next = new Set(now); if (opens) next.add(at); else next.delete(at); return next; });
        if (opens && id === 'acct.open') usage(plugin, at);
        return;
      }
      case 'plg.toAccount': return held.lead({ group: 'accounts', plugin });
      case 'plg.toPlugins': return held.lead({ group: 'plugins', plugin });
      case 'plg.toFlows': return go('flows', plugin ? { line: plugin } : undefined);
      case 'plg.read': return held.read('plugins');
      case 'plg.folder': return void held.run(key, send('plg.folder'));
      case 'plg.use.app': return void held.save(key, ({ view: now }) => send('plg.use.app', { version: now.version, ticked: tickedWith(now, plugin, value === true) }));
      case 'plg.use.plugin': return void held.save(key, async ({ catalogue: now }) => {
        const use = now && useOf(now, plugin);
        return use ? send('plg.use.plugin', { use, on: value === true }) : { end: 'notHere' };
      });
      case 'acct.sign': return void held.run(key, send('acct.sign', { save: route }));
      case 'acct.key.remove': return setAsks({ key, args });
      case 'acct.key.usage': return void held.save(key, ({ view: { version } }) => send('acct.key.usage', { version }));
      case 'fly.airline.choose': return void held.run(key, send('fly.airline.choose'));
      case 'fly.airline.switch': {
        const one = airlineOf(s, value);
        return void (one && held.run(key, send('fly.airline.switch', { id: one.id, name: one.name })));
      }
      case 'acct.key.save': setRefused(null); // falls through
      case 'acct.save': case 'acct.browser': case 'acct.key.limit':
        return void held.save(key, ({ view: { version } }, history) => (history ? send('hist.question.change', { save: route, version, value: value!, history }) : send(id, { save: route, version, value: value! })));
    }
  };
  const model: Told | null = view && catalogue && { s, view, catalogue, stale: problem.plugins !== null, lost, place, open, refused };
  const remove = asks?.args.remove as PluginRoute | undefined;
  return {
    told: model, press,
    draw: (drawn, wires) => (
      <SettingRows rows={drawn} busy={busy} said={said} done={done} kept={kept} words={{ saving: 'Saving', saved: 'Saved' }} onPress={press} wires={wires}
        link={(link) => {
          const { page } = link as typeof link & { page: Parameters<typeof send<'acct.find'>>[1]['page'] };
          // The tablet's own browser can't show it: the PC opens it.
          return __TABLET__ ? <Button kind="link" icon="external" press="acct.find" onPress={() => void outside('acct.find', { page })}>{link.words}</Button>
            : <a className="wl-button wl-button--link" data-press="acct.find" href={link.url} target="_blank" rel="noreferrer">{link.words}</a>;
        }} />
    ),
    asked: asks && remove && (
      <Dialog title={`Remove the saved key of ${String(asks.args.name)}?`} onClose={() => setAsks(null)} actions={[
        { text: 'Keep it', press: 'acct.key.keep', onPress: () => setAsks(null) },
        { text: 'Remove', press: 'acct.key.remove', danger: true, onPress: () => {
          setAsks(null);
          void held.save(asks.key, ({ view: { version } }) => send('acct.key.remove', { remove, version }));
        } },
      ]}>wayPoint can't show it again. To use it later you paste it once more.</Dialog>
    ),
  };
}
