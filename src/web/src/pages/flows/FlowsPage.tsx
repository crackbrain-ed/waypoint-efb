// The Flows page: the line of a flight standing up. Each step says who does it, wayPoint or the pilot, and opens its rows in place. Every
// change goes out by the routes of today, and a switch shows it once the core has saved it.
import { useContext, useEffect, useRef, useState } from 'react';
import { ArrivalContext, PlacesContext } from '../../components/NavRail.tsx';
import { FlowContext } from '../../flowView.ts';
import { flowFor, flowHead, flowOf, lineAt, openFlight, type FlowTold } from '../../stage/flows.ts';
import type { AppMoment } from '../../state.ts';
import { useTools } from '../../tools.ts';
import { Button } from '../../ui/base/Button.tsx';
import { LeadValue } from '../../ui/base/LeadValue.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { ValueGrid } from '../../ui/base/ValueGrid.tsx';
import { Choice } from '../../ui/form/Choice.tsx';
import { SelectBox } from '../../ui/form/SelectBox.tsx';
import { Dialog } from '../../ui/overlay/Dialog.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import type { ArgsOf } from '../../wire/presses/index.ts';
import { Head } from '../Frame.tsx';
import type { PageProps } from '../registry.ts';
import { useHeld } from '../settings/useHeld.ts';
import { AddApp } from './AddApp.tsx';
import { appKey, stepKey, Steps } from './Steps.tsx';

const ADD = 'flow-add', SCAN = 'flow-scan', adds = '[data-press="flows.add.open"]';
const opener = (app: string) => `[data-opens="${app}"]`;

export default function FlowsPage(props: PageProps) {
  // The tablet is another screen of this PC. What a phone leaves to the PC, it leaves too.
  const page: PageProps = __TABLET__ ? { ...props, place: 'device' } : props, { told, lost, nav, place, actions } = page, held = useHeld(page), send = actions.press;
  useTools();
  const { view, catalogue, problem, save } = held, look = useContext(FlowContext), go = useContext(PlacesContext), { opening, onOpened } = useContext(ArrivalContext), { scenario } = look;
  const [open, setOpen] = useState<{ step: string | null; app: string | null }>({ step: null, app: null }), [where, setWhere] = useState<ReadonlySet<string>>(new Set());
  const [adding, setAdding] = useState(false), [forgets, setForgets] = useState<{ id: string; name: string } | null>(null), [first, setFirst] = useState(false);
  const model: FlowTold | null = view && catalogue && { s: told, view, catalogue, lost, place, tablet: __TABLET__, scenario, open: where };
  const flow = model && flowOf(model), head = flowHead(scenario), flight = openFlight(told);

  // The first of these that is there takes the focus, once the page is drawn with it: after a press elsewhere that leads here, and where a row has moved or gone.
  const back = useRef<{ to: string[]; led: boolean } | null>(null);
  useEffect(() => {
    if (!back.current || held.busy.size) return;
    const { to, led } = back.current, at = document.activeElement;
    back.current = null;
    if (!led && at && at !== document.body && at.tagName !== 'H1') return;
    to.map((one) => document.querySelector<HTMLElement>(one)).find((one) => one)?.focus();
  });
  useEffect(() => {
    if (!opening?.line || !flow) return;
    const { step, app, row } = lineAt(flow, opening.line);
    setOpen({ step: step ?? null, app: app ?? null });
    back.current = { led: true, to: [...(app ? [opener(app)] : []), ...(row ? [`#${row}`] : []), ...(step ? [`[data-step="${step}"]>[aria-expanded]`] : []), '[data-press="flows.kind"]'] };
    onOpened();
  });

  // The first look at this PC: reading the installed apps makes the core look. Nothing is saved for it.
  const looked = useRef(false), here = place === 'pc' && view?.apps?.canChange === true, unseen = here && !view.apps!.scanned;
  useEffect(() => {
    if (!unseen || lost || looked.current || open.step !== 'start') return;
    looked.current = true;
    setFirst(true);
    void send('flows.add.list', { from: 'installed' }).then(() => { setFirst(false); held.read('setup'); });
  });

  const toPlugin = (plugin: string, switched: boolean) => {
    // A look, in the background, whether the pilot is still signed in there.
    if (!switched) void send('fly.sessions');
    go('settings', plugin ? { plugin, switched } : undefined);
  };
  const press = (key: string, id: string, args: Record<string, unknown>, value?: string | number | boolean) => {
    const app = args.id as string, on = value === true;
    switch (id) {
      case 'plg.toAccount': return toPlugin(args.plugin as string, false);
      case 'plg.toPlugins': return toPlugin(args.plugin as string, true);
      case 'acct.where': return setWhere((now) => { const next = new Set(now), at = args.key as string; if (!next.delete(at)) next.add(at); return next; });
      case 'acct.find': return void send('acct.find', args as ArgsOf<'acct.find'>[0]);
      case 'flows.add.open': return setAdding(true);
      case 'flows.app.forget': return setForgets(args as { id: string; name: string });
      case 'flows.switch': return void save(key, ({ view: { version } }) => send(id, { version, on, does: args.does as 'tracker' }));
      case 'flows.closing': return void save(key, ({ view: { version } }) => send(id, { version, on }));
      case 'flows.suggested': back.current = { led: false, to: [adds] }; return void save(key, ({ view: { version } }) => send(id, { version }));
      case 'flows.swap': return void save(key, ({ view: { version } }) => send(id, { version, to: value as string }));
      case 'flows.startTool.start': return void save(key, ({ view: { version } }) => send(id, { version, id: app, start: on }));
      case 'flows.startTool.close': return void save(key, ({ view: { version } }) => send(id, { version, id: app, close: on }));
      case 'flows.app.close': return void save(key, ({ view: { version } }) => send(id, { version, id: app, close: on }));
      case 'flows.app.options': return void save(key, ({ view: { version } }) => send(id, { version, id: app, options: value as string }));
      case 'flows.app.moment': back.current = { led: false, to: [opener(app)] }; return void save(key, ({ view: { version } }) => send(id, { version, id: app, moment: value as AppMoment }));
    }
  };
  const forget = ({ id }: { id: string }) => {
    setForgets(null);
    back.current = { led: false, to: [opener(id), adds] };
    void save(appKey(id), ({ view: { version } }) => send('flows.app.forget', { version, id }));
  };
  const add = ({ id }: { id: string }) => {
    setAdding(false);
    setOpen({ step: 'start', app: id });
    void save(ADD, ({ view: { version } }) => send('flows.app.on', { version, id, on: true }));
  };
  const looking = first || held.busy.has(SCAN), said = held.said && [ADD, SCAN].includes(held.said.key) ? held.said.text : null;
  const again = (what: 'setup' | 'plugins', id: 'set.read' | 'plg.read') => <Button kind="quiet" press={id} onPress={() => held.read(what)}>Read again</Button>;
  return (
    <div className="wl-root">
      <AppShell title="Flows" place={place} nav={nav} header={<Head told={told} lost={lost} />}>
        <div className="wl-page-flows">
          {problem.setup && <div className="wl-page-flows__problem"><Sentence tone="failed" icon="failed" second={problem.setup}>Your flows could not be read.</Sentence>{again('setup', 'set.read')}</div>}
          {problem.plugins && <div className="wl-page-flows__problem"><Sentence tone="failed" icon="failed" second={problem.plugins}>The plugins could not be read.</Sentence>{again('plugins', 'plg.read')}</div>}
          {flight && <div className="wl-page-flows__problem"><Sentence icon="flight" second="It is shown on Fly.">{flight}</Sentence><Button kind="quiet" press="nav.place" onPress={() => go(null)}>Open Fly</Button></div>}
          <div className="wl-page-flows__head">
            {flow && <ValueGrid lead={<LeadValue wire="flows.count" label="wayPoint does" figure={flow.does} unit={flow.of} />} />}
            {flow && <div className="wl-page-flows__yours" data-v="flows.yours"><Sentence second={flow.flown}>{flow.yours}</Sentence></div>}
            <div className="wl-page-flows__pick">
              <SelectBox label="Fly with" press="flows.kind" value={{ id: head.way, text: head.ways.find((w) => w.id === head.way)!.text }} icon={head.ways.find((w) => w.id === head.way)!.icon} placeholder="Choose" explain="Decides who books and where the plan comes from."
                options={head.ways} words={{ close: 'Close', reading: 'Reading', none: 'None fits', most: '', count: String }} onPick={(way) => { const to = flowFor(scenario, { way: head.ways.find((w) => w.id === way)!.id }, look.online); look.pick(to.picked, to.online); }} />
              {head.nets && (
                <div className="wl-page-flows__net">
                  <span className="wl-page-flows__label" aria-hidden="true">Network</span>
                  <Choice label="Network" press="flows.network" options={head.nets} value={head.net} onPick={(net) => { const to = flowFor(scenario, { net }); look.pick(to.picked, to.online); }} />
                </div>
              )}
            </div>
          </div>
          {!flow && !problem.setup && !problem.plugins && <Sentence tone={lost ? 'plain' : 'working'} work={!lost}>{lost ? "wayPoint isn't answering. Your flows are read when it is back." : 'Reading your flows'}</Sentence>}
          {flow && (
            <Steps flow={flow} held={held} open={open} onPress={press}
              onOpen={(what, id, to) => setOpen((now) => (what === 'step' ? { step: to ? id : null, app: null } : { ...now, app: to ? id : null }))}
              onStep={(does, on) => void save(stepKey(does), ({ view: { version } }) => send('flows.switch', { version, on, does }))}
              onApp={(app, on) => {
                back.current = { led: false, to: [opener(app.id)] };
                void save(appKey(app.id), ({ view: { version } }) => (app.press === 'flows.app.on' ? send('flows.app.on', { version, id: app.id, on }) : send('flows.startTool.start', { version, id: app.id, start: on })));
              }}
              onMove={(id, up) => void save(appKey(id), ({ view: { version } }) => send('flows.move', { version, scenario, id, up }))}
              adds={here && (
                <div className="wl-page-flows__adds">
                  <Button kind="quiet" press="flows.add.open" onPress={() => setAdding(true)}>Add an app</Button>
                  <Button kind="link" press="flows.scan" disabled={looking} onPress={() => void save(SCAN, ({ view: { version } }) => send('flows.scan', { version }))}>Look again</Button>
                  {looking && <div className="wl-page-flows__told" data-act="act.scan"><Sentence tone="working" icon="search" work={!lost}>Looking on this PC.</Sentence></div>}
                  {said && <div className="wl-page-flows__told"><Sentence tone="failed" icon="failed">{said}</Sentence></div>}
                </div>
              )} />
          )}
        </div>
      </AppShell>
      {adding && <AddApp actions={actions} onPick={add} onClose={() => setAdding(false)} />}
      {forgets && (
        <Dialog title={`Forget ${forgets.name}?`} onClose={() => setForgets(null)} actions={[
          { text: 'Keep it', press: 'flows.app.keep', onPress: () => setForgets(null) }, { text: 'Forget it', press: 'flows.app.forget', danger: true, onPress: () => forget(forgets) },
        ]}>wayPoint forgets its start options, where its file is and the file you approved, on this PC. The app itself is not removed or closed. Flights you have flown keep its name, and a copy you saved earlier with Reset still holds its options.</Dialog>
      )}
    </div>
  );
}
