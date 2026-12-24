import { useEffect, useRef, type ReactNode } from 'react';
import { AppIcon } from '../base/AppIcon.tsx';
import { Button } from '../base/Button.tsx';
import { Icon } from '../base/Icon.tsx';
import { Switch } from '../form/Switch.tsx';

export interface ListedApp {
  id: string;
  /** Its sign; without one it has the plain sign of an app. */
  icon?: string;
  name: string;
  on: boolean;
  /** What is to know of it, with its mark where something is wrong: "Not found", "Not signed in". */
  state?: { text: string; tone?: 'caution' };
  /** The change is being saved. */
  busy?: boolean;
  /** In place of the switch: where it can be changed. */
  link?: { text: string; press: string; onPress: () => void };
  /** What else can be set for it, under its row. */
  more?: ReactNode;
}
export interface AppRowsProps {
  apps: readonly ListedApp[];
  onSwitch: (id: string, on: boolean) => void;
  /** The apps that are on can go earlier or later. The names are those of the two buttons: "Example Tracker earlier". */
  order?: { onMove: (id: string, by: -1 | 1) => void; press: { earlier: string; later: string }; earlier: (app: string) => string; later: (app: string) => string };
  press: string;
  switchName: (app: string) => string;
  /** On a device: nothing can be pressed, and a word stands in place of each switch. */
  readOnly?: { on: string; off: string };
}

/** The apps that were found, in the order they start. */
export function AppRows({ apps, onSwitch, order, press, switchName, readOnly }: AppRowsProps) {
  const list = useRef<HTMLUListElement>(null), moved = useRef<{ id: string; way: 'earlier' | 'later'; from: string } | null>(null);
  const on = apps.filter((a) => a.on), arrows = order && !readOnly, now = on.map((a) => a.id).join('\n');
  // The app that has moved keeps the focus. At the end of the way its button can't be pressed any more: the other one has it then.
  useEffect(() => {
    const last = moved.current;
    // Drawn again before the new order has come: it waits on.
    if (!last || last.from === now) return;
    moved.current = null;
    const both = [...list.current!.querySelectorAll<HTMLButtonElement>('[data-app]')].filter((b) => b.dataset.app === last.id), at = document.activeElement;
    // The pilot has gone on to something else meanwhile: the focus stays there.
    if (at && at !== document.body && !both.includes(at as HTMLButtonElement)) return;
    (both.find((b) => b.dataset.way === last.way && !b.disabled) ?? both.find((b) => !b.disabled))?.focus();
  }, [apps]);
  const move = (app: ListedApp, way: 'earlier' | 'later', label: string) => {
    const at = on.indexOf(app), end = way === 'earlier' ? 0 : on.length - 1;
    return (
      <button type="button" className="wl-app-rows__move" data-press={order!.press[way]} data-app={app.id} data-way={way} aria-label={label} disabled={at === end}
        onClick={() => { moved.current = { id: app.id, way, from: now }; order!.onMove(app.id, way === 'earlier' ? -1 : 1); }}>
        <Icon name={way === 'earlier' ? 'arrow-up' : 'arrow-down'} size={18} />
      </button>
    );
  };
  return (
    <ul ref={list}>
      {apps.map((app) => (
        <li className="wl-app-rows__app" key={app.id}>
          <AppIcon id={app.icon ?? ''} />
          <span className="wl-app-rows__name">
            {app.name}
            {app.state && <span className="wl-app-rows__state" data-tone={app.state.tone}>{app.state.tone && <Icon name="needs-you" size={18} />}{app.state.text}</span>}
          </span>
          {arrows && app.on && <span className="wl-app-rows__order">{move(app, 'earlier', order.earlier(app.name))}{move(app, 'later', order.later(app.name))}</span>}
          <span className="wl-app-rows__end">
            {readOnly ? <span className="wl-app-rows__state">{app.on ? readOnly.on : readOnly.off}</span>
              : app.link ? <Button kind="link" press={app.link.press} onPress={app.link.onPress}>{app.link.text}</Button>
              : <Switch on={app.on} label={switchName(app.name)} press={press} busy={app.busy} onPress={(to) => onSwitch(app.id, to)} />}
          </span>
          {app.more && !readOnly && <div className="wl-app-rows__more">{app.more}</div>}
        </li>
      ))}
    </ul>
  );
}
