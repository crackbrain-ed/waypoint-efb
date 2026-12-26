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
  state?: { text: string; tone?: 'caution'; wire?: string };
  /** Sentences under its name. */
  notes?: readonly string[];
  /** The press of its switch, where it is not that of the list. */
  press?: string;
  /** The name of its switch, where it is not that of the list. */
  switchName?: string;
  /** The change is being saved. */
  busy?: boolean;
  /** In place of the switch: where it can be changed. */
  link?: { text: string; name?: string; press: string; onPress: () => void };
  /** In place of the switch, where nobody switches it here. */
  word?: string;
  /** What else can be set for it, under its row. */
  more?: ReactNode;
  /** Its name opens and shuts what is under it. Left out for one that has nothing to open. */
  open?: boolean;
  /** The word over it, where a part of the list begins. */
  part?: string;
  /** The names of its two buttons, null for a way that has ended. Without it an app that is on goes from the first place to the last. */
  way?: { earlier: string | null; later: string | null } | null;
}
export interface AppRowsProps {
  apps: readonly ListedApp[];
  onSwitch: (id: string, on: boolean) => void;
  /** The apps that are on can go earlier or later. The names are those of the two buttons: "Example Tracker earlier". */
  order?: { /** A change is being saved: the buttons stand still, for the list they go by is about to change. */ busy?: boolean; onMove: (id: string, by: -1 | 1) => void; press: { earlier: string; later: string }; earlier: (app: string) => string; later: (app: string) => string };
  press: string;
  switchName: (app: string) => string;
  /** For the apps that open. */
  opens?: { press: string; onOpen: (id: string, open: boolean) => void };
  /** On a device: nothing can be pressed, and a word stands in place of each switch. */
  readOnly?: { on: string; off: string };
}

/** The apps that were found, in the order they start. */
export function AppRows({ apps, onSwitch, order, press, switchName, opens, readOnly }: AppRowsProps) {
  const list = useRef<HTMLUListElement>(null), moved = useRef<{ id: string; way: 'earlier' | 'later'; from: string } | null>(null);
  const on = apps.filter((a) => a.on), arrows = order && !readOnly, now = (apps.some((a) => a.way) ? apps : on).map((a) => a.id).join('\n');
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
  const move = (app: ListedApp, way: 'earlier' | 'later', called: string) => {
    const at = on.indexOf(app), ended = app.way ? app.way[way] === null : at === (way === 'earlier' ? 0 : on.length - 1);
    return (
      <button type="button" className="wl-app-rows__move" data-press={order!.press[way]} data-app={app.id} data-way={way} aria-label={called} disabled={ended} aria-disabled={order!.busy || undefined}
        onClick={() => { if (order!.busy) return; moved.current = { id: app.id, way, from: now }; order!.onMove(app.id, way === 'earlier' ? -1 : 1); }}>
        <Icon name={way === 'earlier' ? 'arrow-up' : 'arrow-down'} size={18} />
      </button>
    );
  };
  const inside = (app: ListedApp) => (
    <>
      {app.name}
      {app.state && <span className="wl-app-rows__state" data-tone={app.state.tone} data-v={app.state.wire}>{app.state.tone && <Icon name="needs-you" size={18} />}{app.state.text}</span>}
    </>
  );
  return (
    <ul ref={list}>
      {apps.flatMap((app) => [app.part && <li className="wl-app-rows__part" key={`part ${app.id}`}><h3>{app.part}</h3></li>, (
        <li className="wl-app-rows__app" key={app.id}>
          <AppIcon id={app.icon ?? ''} />
          {opens && app.open !== undefined && !readOnly ? (
            <button type="button" className="wl-app-rows__name wl-app-rows__name--opens" data-press={opens.press} data-opens={app.id} aria-expanded={app.open} onClick={() => opens.onOpen(app.id, !app.open)}>
              <span className="wl-app-rows__inside">{inside(app)}</span><span className="wl-app-rows__turn"><Icon name="chevron-down" size={18} /></span>
            </button>
          ) : <span className="wl-app-rows__name">{inside(app)}</span>}
          <div className="wl-app-rows__notes" role="status">{app.notes?.map((note) => <p key={note}>{note}</p>)}</div>
          {arrows && (app.way === undefined ? app.on : app.way) && <span className="wl-app-rows__order">{move(app, 'earlier', app.way?.earlier ?? order.earlier(app.name))}{move(app, 'later', app.way?.later ?? order.later(app.name))}</span>}
          <span className="wl-app-rows__end">
            {readOnly ? <span className="wl-app-rows__state">{app.on ? readOnly.on : readOnly.off}</span>
              : app.word !== undefined ? <span className="wl-app-rows__state">{app.word}</span>
              : app.link ? <Button kind="link" press={app.link.press} name={app.link.name} onPress={app.link.onPress}>{app.link.text}</Button>
              : <Switch on={app.on} label={app.switchName ?? switchName(app.name)} press={app.press ?? press} busy={app.busy} onPress={(to) => onSwitch(app.id, to)} />}
          </span>
          {app.more && !readOnly && <div className="wl-app-rows__more">{app.more}</div>}
        </li>
      )])}
    </ul>
  );
}
