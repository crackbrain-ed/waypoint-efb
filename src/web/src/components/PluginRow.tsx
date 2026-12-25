// One plugin: its drawing, name, state and what it gives, the switch of a program, and its settings opened in place.
import type { Plugin, PluginState } from '../state.ts';
import { Icon } from './Icon.tsx';
import { PluginField, type PluginPage } from './PluginField.tsx';
import { ToolTile } from './ToolTile.tsx';

const states: Record<PluginState, { words: string; icon?: string; mark?: string }> = {
  on: { words: 'On' }, off: { words: 'Off', icon: 'power' }, notFound: { words: 'Not found on this PC', icon: 'mismatch', mark: 'missing' },
  notSetUp: { words: 'Not set up', icon: 'plug' }, signInNeeded: { words: 'Sign-in needed', icon: 'hand', mark: 'needs-you' }, failed: { words: 'Failed', icon: 'failed', mark: 'failed' },
  notUsed: { words: 'Not used', icon: 'mismatch' },
};

export const nameId = (plugin: string) => `plugin-name-${plugin}`;
export const panelId = (plugin: string) => `plugin-panel-${plugin}`;

/** What stands in the opened row: until its account is there, only the field for it. */
const shownOf = ({ settings = [] }: Plugin) => {
  const empty = settings.filter((s) => s.kind === 'account' && !s.value);
  return empty.length > 0 ? empty : settings;
};

export function PluginRow({ plugin, stale, open: wanted, toggle, tick, page, refused, onSaved }: {
  plugin: Plugin;
  /** What the core said of it is from before: only its name and what it is for still stand. */
  stale: boolean; open: boolean; toggle: () => void;
  /** Switches the use of a program or of the pilot's own profile on or off. */
  tick: (on: boolean) => void; page: PluginPage;
  /** Its service refused the saved key: the field says so until a new one is saved. */
  refused?: boolean; onSaved: () => void;
}) {
  const { id, name } = plugin;
  const ticked = plugin.use ? !plugin.isOff && plugin.state !== 'off' : plugin.ticked;
  const state = (stale ? undefined : states[plugin.state]) ?? { words: "Can't tell: not read again" };
  const settings = stale ? [] : shownOf(plugin);
  const open = wanted && settings.length > 0;
  const word = settings.some((s) => s.canChange) ? 'Change' : 'Details';
  return (
    <li className="wp-flow-step" data-state={state.mark} data-open={open ? '' : undefined}>
      <ToolTile id={id} icon={plugin.icon ?? 'box'} tint={plugin.tint ?? 'slate'} size="sm" />
      <span className="wp-flow-step__text">
        <span className="wp-flow-step__head">
          <span className="wp-flow-step__name" id={nameId(id)} tabIndex={-1}>{name}</span>
          {plugin.yours && <span className="wp-badge">Yours</span>}
          <span className="wp-flow-step__state">{state.icon && <Icon name={state.icon} />}{state.words}</span>
          {settings.length > 0 && (
            <button type="button" className="wp-button wp-button--ghost wp-button--sm wp-flow-step__toggle" aria-label={`${word} ${name}`}
              aria-expanded={open} aria-controls={open ? panelId(id) : undefined} onClick={toggle}>{word}<Icon name="chevron-down" /></button>
          )}
        </span>
        {plugin.benefit && <span className="wp-flow-step__note">{plugin.benefit}</span>}
        {!stale && plugin.state === 'failed' && <>
          {plugin.reason && <span className="wp-flow-step__left">{plugin.reason}</span>}
          <span className="wp-flow-step__note">Its values say can't tell; its step asks you.</span>
        </>}
        {!stale && plugin.state === 'notUsed' && <span className="wp-flow-step__left">{plugin.reason}</span>}
      </span>
      <span className="wp-flow-step__control">
        {/* One that is ticked and gone from the PC can still be switched off. Which programs are used is chosen on the PC. */}
        {!stale && ticked !== undefined && (__TABLET__ ? <span className="wp-flow-step__state">On the PC.</span> : (
          <button type="button" className="wp-switch" role="switch" aria-checked={ticked} aria-label={`Use ${name}`}
            disabled={page.busy || (plugin.state === 'notFound' && !ticked)} onClick={() => tick(!ticked)}><span className="wp-switch__thumb" /></button>
        ))}
      </span>
      {open && (
        <div className="wp-flow-step__panel" id={panelId(id)} role="group" aria-label={name}>
          {settings.map((setting) => <PluginField key={setting.key} plugin={plugin} setting={setting} page={page} refused={refused} onSaved={onSaved} />)}
        </div>
      )}
    </li>
  );
}
