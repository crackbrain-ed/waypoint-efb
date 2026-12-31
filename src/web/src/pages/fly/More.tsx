// "More": what is one press away around a flight, on every page. A quiet press at the end of the head, and on a phone the last entry of the
// bar at the bottom, which opens a sheet. It changes nothing by itself: the two ways out of the flight ask first (around/Dialogs.tsx).
import { useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { PlacesContext } from '../../places.ts';
import { countdownOf, moreOf, type Ending, type List, type More } from '../../stage/dialogs.ts';
import { stageModel } from '../../stage/model.ts';
import { useTools, withRole } from '../../tools.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Icon } from '../../ui/base/Icon.tsx';
import { MoreList, type MoreRow } from '../../ui/base/MoreList.tsx';
import { Choice } from '../../ui/form/Choice.tsx';
import { Row } from '../../ui/form/Row.tsx';
import { Popover } from '../../ui/overlay/Popover.tsx';
import type { NavRailProps } from '../../ui/shell/NavRail.tsx';
import type { Actions } from '../../wire/actions.ts';
import { may, type Place } from '../../wire/place.ts';
import type { PressId } from '../../wire/presses/index.ts';
import { Counting } from '../around/Counting.tsx';
import { OutLink, useOutside } from '../outside.tsx';
import type { Told } from '../registry.ts';
import type { Front } from './front.ts';
import { GoingPanel } from './Going.tsx';

export interface MoreProps {
  /** Null: there is no "More" yet. */
  told: Told | null;
  lost: boolean;
  place: Place;
  /** Without a PIN there is nothing to lock. */
  pinSet: boolean;
  actions: Actions;
  onFlows: () => void;
  onEnding: (next: Ending) => void;
  setupVersion: () => Promise<string>;
  front: Front;
  /** Brings an ask forward, on Fly. */
  onBring: (ask: string) => void;
}
type View = 'menu' | 'asks' | 'apps' | 'record' | 'going';

const WORDS = [{ id: 'text', text: 'Text' }, { id: 'figures', text: 'Figures' }] as const;

/** How the brief is shown, on every device and for every later flight. */
function Briefing({ figures, lost, actions, setupVersion }: { figures: boolean } & Pick<MoreProps, 'lost' | 'actions' | 'setupVersion'>) {
  const [busy, setBusy] = useState(false), [refused, setRefused] = useState<string>();
  const pick = async (id: string) => {
    setBusy(true);
    setRefused(undefined);
    try {
      const went = await actions.press('more.figures', { version: await setupVersion(), on: id === 'figures' });
      if (went.end === 'refused') setRefused([went.says, went.fix].filter(Boolean).join(' '));
    } catch (e) { setRefused((e as Error).message); }
    setBusy(false);
  };
  return <ul className="wl-page-around__brief"><Row label="Briefing" says={refused}><Choice options={WORDS} value={figures ? 'figures' : 'text'} press="more.figures" onPick={(id) => void pick(id)} small busy={busy} disabled={lost} /></Row></ul>;
}

function Entry({ icon, press, onPress, children }: { icon: string; press: PressId; onPress: () => void; children: ReactNode }) {
  return <button type="button" className="wl-menu__item" data-press={press} onClick={onPress}><Icon name={icon} /><span>{children}</span></button>;
}

function Menu({ more, pinSet, lost, place, actions, setupVersion, onFlows, onEnding, onView, onClose }: { more: More; onView: (view: View) => void; onClose: () => void } & Omit<MoreProps, 'told' | 'front' | 'onBring'>) {
  const { callsign, route, facts, real, charts, ending } = more, outside = useOutside(actions), go = useContext(PlacesContext);
  /** It closes first, so that what comes next has the focus. */
  const then = (go: () => void) => () => { onClose(); go(); };
  // The field for a new key is on the PC only. The tablet is another screen of that PC, and leaves it there too.
  const onPc = !__TABLET__ && may('more.key', place), toKey = then(() => go('settings', { plugin: withRole('realFlights'), refused: true }));
  const rows: MoreRow[] = [...facts, ...(real ? [real.newKey && !onPc ? { ...real.row, text: `${real.row.text} Paste a new key on the PC.` } : real.row] : [])];
  return (
    <>
      {(callsign || route) && <p className="wl-page-around__whole">{callsign && <b>{callsign}</b>} {route && (typeof route === 'string' ? route : <span>{route.from}{route.to && <> to {route.to}</>}</span>)}</p>}
      {rows.length > 0 && <MoreList rows={rows} actions={real?.newKey && onPc && <Button kind="link" press="more.key" onPress={toKey}>Paste a new key</Button>} />}
      <Briefing figures={more.figures} lost={lost} actions={actions} setupVersion={setupVersion} />
      <div className="wl-menu wl-page-around__entries">
        {more.asks && <Entry icon="list" press="more.asks" onPress={() => onView('asks')}>Asks and steps in this flight{more.count && <span className="wl-menu__note">{more.count.n} {more.count.words}</span>}</Entry>}
        <Entry icon="power" press="more.apps" onPress={() => onView('apps')}>Apps</Entry>
        {more.going && <Entry icon={more.going.to === more.going.from ? 'return' : 'divert'} press="more.going" onPress={() => onView('going')}>{more.going.title}</Entry>}
        {more.record && <Entry icon="stages" press="more.record" onPress={() => onView('record')}>Flight record</Entry>}
        {charts && <OutLink className="wl-menu__item" href={charts.href} press="more.charts" onGo={onClose} onOpen={() => void outside('more.charts', { flight: charts.flight })}><Icon name="map" /><span>Charts</span><Icon name="external" size={18} /></OutLink>}
        {more.flows && <Entry icon="flows" press="more.flows" onPress={then(onFlows)}>Change the start order in Flows</Entry>}
        {pinSet && <Entry icon="lock" press="more.lock" onPress={then(() => void actions.press('more.lock'))}>Lock</Entry>}
      </div>
      {more.emergency && <div className="wl-menu wl-page-around__entries"><Entry icon="error" press="emg.turn" onPress={then(() => void actions.press('emg.turn', more.emergency!))}>{more.emergency.on ? 'Emergency' : 'End emergency'}</Entry></div>}
      {ending && (
        <div className="wl-menu wl-page-around__entries">
          {ending.kind === 'tonight' ? <Entry icon="x" press="more.tonight" onPress={then(() => onEnding(ending))}>Stop for tonight</Entry> : ending.kind === 'cancel' ? <Entry icon="x" press="more.cancel" onPress={then(() => onEnding(ending))}>Cancel this flight</Entry> : <Entry icon="stopped" press="more.end" onPress={then(() => onEnding(ending))}>End this flight</Entry>}
        </div>
      )}
    </>
  );
}

/** The button of the head, the entry of the bar, and what they open. Null where there is no "More". */
export function useMoreEntry({ told, lost, front, onBring, ...rest }: MoreProps): { button: ReactNode; bar: NavRailProps['more']; panel: ReactNode } | null {
  const names = useTools(), more = useMemo(() => told && moreOf(told, lost, { front: front.ask, later: front.later }), [told, lost, names, front.ask, front.later]);
  const brings = useMemo(() => !!told && !lost && stageModel(told, { lost }).built, [told, lost, names]);
  const [view, setView] = useState<View | null>(null), opener = useRef<HTMLElement>(null), close = () => setView(null);
  // A countdown that begins is seen first: the panel, which may be scrolled, makes room for the page. Opened again, it has the button too.
  const counts = !!told && !!countdownOf(told, lost);
  useEffect(() => { if (counts) close(); }, [counts]);
  const list: List | null | undefined = view === 'asks' ? more?.asks : view === 'apps' ? more?.apps : view === 'record' ? more?.record : null, going = view === 'going' ? more?.going : null;
  const gone = view !== null && (!more || (view !== 'menu' && !list && !going));
  useEffect(() => { if (gone) close(); }, [gone]);
  if (!more) return null;
  const open = view !== null && !gone, onPress = (from: HTMLElement) => { opener.current = from; setView(open ? null : 'menu'); };
  const count = more.count && <span className="wl-page-around__count">{more.count.n}<span className="wl-said"> {more.count.words}</span></span>;
  return {
    button: <button type="button" className="wl-button wl-button--quiet" data-press="more.open" aria-haspopup="dialog" aria-expanded={open} onClick={(e) => onPress(e.currentTarget)}>More{count && <>{' '}{count}</>}</button>,
    bar: { text: 'More', press: 'more.open', onPress, open, count: more.count ?? undefined },
    panel: open && (
      <Popover key={view} anchor={opener} open onClose={close} title={list?.title ?? going?.title ?? 'More'} heading close="Close">
        {told && counts && <div className="wl-page-around__first"><Counting told={told} lost={lost} actions={rest.actions} /></div>}
        {list ? <>{list.why && <p className="wl-page-around__why">{list.why}</p>}<MoreList rows={list.rows.map(({ bring, ...row }) => ({ ...row, ...(bring && brings && { press: { id: 'more.bring', run: () => { close(); onBring(bring); } } }) }))} names={view === 'asks'} /></>
          : going ? <GoingPanel going={going} lost={lost} actions={rest.actions} /> : <Menu more={more} lost={lost} {...rest} onView={setView} onClose={close} />}
      </Popover>
    ),
  };
}
