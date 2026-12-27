// The apps of this PC with all that can be done to them: their switches and rows, "Add an app", the look for apps, and forgetting one. Flows
// has them in its step, the first start at its first stop.
import { useContext, useEffect, useRef, useState } from 'react';
import { PlacesContext } from '../../places.ts';
import type { FlowApp } from '../../stage/flows.ts';
import type { AppMoment } from '../../state.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { Dialog } from '../../ui/overlay/Dialog.tsx';
import type { ArgsOf } from '../../wire/presses/index.ts';
import { useOutside } from '../outside.tsx';
import type { PageProps } from '../registry.ts';
import type { Held } from '../settings/useHeld.ts';
import { AddApp } from './AddApp.tsx';
import { appKey } from './Steps.tsx';

const ADD = 'flow-add', SCAN = 'flow-scan', adds = '[data-press="flows.add.open"]';
export const opener = (app: string) => `[data-opens="${app}"]`;

export interface AppsOf {
  page: Pick<PageProps, 'lost' | 'place' | 'actions'>;
  held: Held;
  /** The apps are on the page now: the first look at this PC is made for them. */
  seen: boolean;
  /** An app was added: it is opened. */
  onAdded: (id: string) => void;
  /** How a change of an app goes out, where something goes before it. */
  save?: Held['save'];
}

export function useApps({ page: { lost, place, actions }, held, seen, onAdded, save = held.save }: AppsOf) {
  const send = actions.press, outside = useOutside(actions), go = useContext(PlacesContext), { view } = held;
  const [where, setWhere] = useState<ReadonlySet<string>>(new Set()), [adding, setAdding] = useState(false), [forgets, setForgets] = useState<{ id: string; name: string } | null>(null), [first, setFirst] = useState(false);

  // The first of these that is there takes the focus, once the page is drawn with it: after a press elsewhere that leads here, and where a row has moved or gone.
  const back = useRef<{ to: string[]; led: boolean } | null>(null);
  useEffect(() => {
    if (!back.current || held.busy.size) return;
    const { to, led } = back.current, at = document.activeElement;
    back.current = null;
    if (!led && at && at !== document.body && at.tagName !== 'H1') return;
    to.map((one) => document.querySelector<HTMLElement>(one)).find((one) => one)?.focus();
  });
  const focus = (to: string[], led = false) => { back.current = { to, led }; };

  // The first look at this PC: reading the installed apps makes the core look. Nothing is saved for it.
  const looked = useRef(false), here = place === 'pc' && view?.apps?.canChange === true, unseen = here && !view.apps!.scanned;
  useEffect(() => {
    if (!unseen || lost || looked.current || !seen) return;
    looked.current = true;
    setFirst(true);
    void send('flows.add.list', { from: 'installed' }).then(() => { setFirst(false); held.read('setup'); });
  });

  const toPlugin = (plugin: string, switched: boolean) => {
    // A look, in the background, whether the pilot is still signed in there.
    if (!switched) void send('fly.sessions');
    go('settings', plugin ? { plugin, switched } : undefined);
  };
  /** A press in a row of an app or of its help. False: it is another one's. */
  const press = (key: string, id: string, args: Record<string, unknown>, value?: string | number | boolean): boolean => {
    const app = args.id as string, on = value === true;
    switch (id) {
      case 'plg.toAccount': toPlugin(args.plugin as string, false); break;
      case 'plg.toPlugins': toPlugin(args.plugin as string, true); break;
      case 'acct.where': setWhere((now) => { const next = new Set(now), at = args.key as string; if (!next.delete(at)) next.add(at); return next; }); break;
      case 'acct.find': void outside('acct.find', args as ArgsOf<'acct.find'>[0]); break;
      case 'flows.add.open': setAdding(true); break;
      case 'flows.app.forget': setForgets(args as { id: string; name: string }); break;
      case 'flows.swap': void save(key, ({ view: { version } }) => send(id, { version, to: value as string })); break;
      case 'flows.startTool.start': void save(key, ({ view: { version } }) => send(id, { version, id: app, start: on })); break;
      case 'flows.startTool.close': void save(key, ({ view: { version } }) => send(id, { version, id: app, close: on })); break;
      case 'flows.app.close': void save(key, ({ view: { version } }) => send(id, { version, id: app, close: on })); break;
      case 'flows.app.skip': focus([opener(app)]); void save(key, () => send(id, { id: app })); break;
      case 'flows.app.options': void save(key, ({ view: { version } }) => send(id, { version, id: app, options: value as string })); break;
      case 'flows.app.project': void save(key, ({ view: { version } }) => send(id, { version, id: app, project: value as string })); break;
      case 'flows.app.moment': focus([opener(app)]); void save(key, ({ view: { version } }) => send(id, { version, id: app, moment: value as AppMoment })); break;
      default: return false;
    }
    return true;
  };
  const turn = (app: FlowApp, on: boolean) => {
    focus([opener(app.id)]);
    void save(appKey(app.id), ({ view: { version } }) => (app.press === 'flows.app.on' ? send('flows.app.on', { version, id: app.id, on }) : send('flows.startTool.start', { version, id: app.id, start: on })));
  };
  const forget = ({ id }: { id: string }) => {
    setForgets(null);
    focus([opener(id), adds]);
    void save(appKey(id), ({ view: { version } }) => send('flows.app.forget', { version, id }));
  };
  const add = ({ id }: { id: string }) => {
    setAdding(false);
    // Where the list was shut, the button that was pressed goes with it: the focus is at the new app then.
    focus([opener(id), adds]);
    onAdded(id);
    void save(ADD, ({ view: { version } }) => send('flows.app.on', { version, id, on: true }));
  };
  const opens = <Button kind="quiet" press="flows.add.open" onPress={() => setAdding(true)}>Add an app</Button>, failed = (text: string) => <div className="wl-page-flows__told"><Sentence tone="failed" icon="failed">{text}</Sentence></div>;
  const looking = first || held.busy.has(SCAN), said = held.said && [ADD, SCAN].includes(held.said.key) ? held.said.text : null;
  return {
    where, press, turn, focus, adds, here, looking,
    /** Under the list: add one, look again. */
    under: here && (
      <div className="wl-page-flows__adds">
        {opens}
        <Button kind="link" press="flows.scan" disabled={looking} onPress={() => void held.save(SCAN, ({ view: { version } }) => send('flows.scan', { version }))}>Look again</Button>
        {looking && <div className="wl-page-flows__told" data-act="act.scan"><Sentence tone="working" icon="search" work={!lost}>Looking on this PC.</Sentence></div>}
        {said && failed(said)}
      </div>
    ),
    /** While the list is shut: add one, and what became of that. */
    shut: here && <div className="wl-page-flows__adds wl-page-flows__adds--shut">{opens}{held.said?.key === ADD && failed(held.said.text)}</div>,
    /** What lies over the page. */
    over: (
      <>
        {adding && <AddApp actions={actions} onPick={add} onClose={() => setAdding(false)} />}
        {forgets && (
          <Dialog title={`Forget ${forgets.name}?`} onClose={() => setForgets(null)} actions={[
            { text: 'Keep it', press: 'flows.app.keep', onPress: () => setForgets(null) }, { text: 'Forget it', press: 'flows.app.forget', danger: true, onPress: () => forget(forgets) },
          ]}>wayPoint forgets its start options, where its file is and the file you approved, on this PC. The app itself is not removed or closed. Flights you have flown keep its name, and a copy you saved earlier with Reset still holds its options.</Dialog>
        )}
      </>
    ),
  };
}
