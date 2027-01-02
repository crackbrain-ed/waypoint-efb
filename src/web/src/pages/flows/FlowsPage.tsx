// The Flows page: the line of a flight standing up. Each step says who does it, wayPoint or the pilot, and opens its rows in place. Every
// change goes out by the routes of today, and a switch shows it once the core has saved it.
import { useContext, useEffect, useRef, useState } from 'react';
import { CHECK_AGAIN } from '../../phrases.ts';
import { ArrivalContext, PlacesContext } from '../../places.ts';
import { FlowContext } from '../../flowView.ts';
import { appAt, flowFor, flowHead, flowOf, lineAt, openFlight, switchAt, versionsOut, type FlowTold } from '../../stage/flows.ts';
import { placeLine } from '../../stage/placeLine.ts';
import { useTools } from '../../tools.ts';
import { Button } from '../../ui/base/Button.tsx';
import { LeadValue } from '../../ui/base/LeadValue.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { ValueGrid } from '../../ui/base/ValueGrid.tsx';
import { Choice } from '../../ui/form/Choice.tsx';
import { SelectBox } from '../../ui/form/SelectBox.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { Head } from '../Frame.tsx';
import type { PageProps } from '../registry.ts';
import { useHeld } from '../settings/useHeld.ts';
import { appKey, stepKey, Steps } from './Steps.tsx';
import { opener, useApps } from './useApps.tsx';

export default function FlowsPage(props: PageProps) {
  // The tablet is another screen of this PC. What a phone leaves to the PC, it leaves too.
  const page: PageProps = __TABLET__ ? { ...props, place: 'device' } : props, { told, lost, nav, place } = page, held = useHeld(page), send = page.actions.press;
  useTools();
  const { view, catalogue, problem, save } = held, look = useContext(FlowContext), go = useContext(PlacesContext), { opening, onOpened } = useContext(ArrivalContext), { scenario } = look;
  const [open, setOpen] = useState<{ step: string | null; app: string | null }>({ step: null, app: null });
  const apps = useApps({ page, held, seen: open.step === 'start', onAdded: (id) => setOpen({ step: 'start', app: id }) });
  const model: FlowTold | null = view && catalogue && { s: told, view, catalogue, lost, place, tablet: __TABLET__, scenario, open: apps.where };
  const flow = model && flowOf(model), head = flowHead(scenario), flight = openFlight(told);

  // The rows say what is out, and they come with the setup: it is read again once that has changed, also by a flight that begins or ends.
  const versions = versionsOut(told), seen = useRef(versions);
  useEffect(() => {
    if (seen.current === versions) return;
    seen.current = versions;
    if (!lost) held.read('setup');
  }, [versions]);

  useEffect(() => {
    if (!(opening?.line || opening?.app || opening?.row || opening?.leftOff) || !flow) return;
    const { step, app, row }: ReturnType<typeof lineAt> = opening.leftOff ? switchAt(flow, opening.leftOff) : opening.row ? { step: 'start', row: opening.row } : opening.app ? appAt(flow, opening.app) : lineAt(flow, opening.line!);
    setOpen({ step: step ?? null, app: app ?? null });
    apps.focus([...(app ? [opener(app)] : []), ...(row ? [`#${row}`] : []), ...(step ? [...(opening.leftOff ? [`[data-step="${step}"]>span>[data-press="flows.switch"]`] : []), `[data-step="${step}"]>[aria-expanded]`] : []), ...(opening.leftOff ? [] : ['[data-press="flows.kind"]'])], true);
    onOpened();
  });

  const press = (key: string, id: string, args: Record<string, unknown>, value?: string | number | boolean) => {
    if (apps.press(key, id, args, value)) return;
    const on = value === true;
    switch (id) {
      case 'flows.switch': return void save(key, ({ view: { version } }) => send(id, { version, on, does: args.does as 'tracker' }));
      case 'flows.disconnectAfter': return void save(key, ({ view: { version } }) => send(id, { version, value: String(value) }));
      case 'flows.closing': case 'flows.closing.administrator': return void save(key, ({ view: { version } }) => send(id, { version, on }));
      case 'flows.suggested': apps.focus([apps.adds]); return void save(key, ({ view: { version } }) => send(id, { version }));
    }
  };
  const again = (what: 'setup' | 'plugins', id: 'set.read' | 'plg.read') => <Button kind="quiet" press={id} onPress={() => held.read(what)}>{CHECK_AGAIN}</Button>;
  return (
    <div className="wl-root">
      <AppShell title="Flows" about={placeLine(told, 'flows')} place={place} nav={nav} header={<Head told={told} lost={lost} />}>
        <div className="wl-page-flows">
          {problem.setup && <div className="wl-page-flows__problem"><Sentence tone="failed" icon="failed" second={problem.setup}>Your flows were not read.</Sentence>{again('setup', 'set.read')}</div>}
          {problem.plugins && <div className="wl-page-flows__problem"><Sentence tone="failed" icon="failed" second={problem.plugins}>The plugins were not read.</Sentence>{again('plugins', 'plg.read')}</div>}
          {flight && <div className="wl-page-flows__problem"><Sentence icon="flight" second="It is shown on Fly.">{flight}</Sentence><Button kind="quiet" press="nav.place" onPress={() => go(null)}>Open Fly</Button></div>}
          <div className="wl-page-flows__head">
            {flow && <ValueGrid lead={<LeadValue wire="flows.count" label="wayPoint does" figure={flow.does} unit={flow.of} />} />}
            {flow && <div className="wl-page-flows__yours" data-v="flows.yours"><Sentence second={flow.flown}>{flow.yours}</Sentence></div>}
            <div className="wl-page-flows__pick">
              <SelectBox label="Fly with" press="flows.kind" value={{ id: head.way, text: head.ways.find((w) => w.id === head.way)!.text }} icon={head.ways.find((w) => w.id === head.way)!.icon} placeholder="Choose" explain="Decides who books and where the plan comes from."
                options={head.ways} words={{ close: 'Close', reading: 'Reading', none: 'None fits', most: '', count: String }} onPick={(way) => { const to = flowFor(scenario, { way: head.ways.find((w) => w.id === way)!.id }, look.online); look.pick(to.picked, to.online); }} />
              {head.nets && (
                <div className="wl-page-flows__net">
                  <Choice boxed label="Network" press="flows.network" options={head.nets} value={head.net} onPick={(net) => { const to = flowFor(scenario, { net }); look.pick(to.picked, to.online); }} />
                </div>
              )}
            </div>
          </div>
          {!flow && !problem.setup && !problem.plugins && <Sentence tone={lost ? 'plain' : 'working'} work={!lost}>{lost ? "Your flows are read when wayPoint is back." : 'Reading your flows'}</Sentence>}
          {flow && (
            <Steps flow={flow} held={held} open={open} onPress={press}
              onOpen={(what, id, to) => setOpen((now) => (what === 'step' ? { step: to ? id : null, app: null } : { ...now, app: to ? id : null }))}
              onStep={(does, on) => void save(stepKey(does), ({ view: { version } }) => send('flows.switch', { version, on, does }))}
              onApp={apps.turn}
              onMove={(id, up) => void save(appKey(id), ({ view: { version } }) => send('flows.move', { version, scenario, id, up }))}
              adds={apps.under} shut={apps.shut} />
          )}
        </div>
      </AppShell>
      {apps.over}
    </div>
  );
}
