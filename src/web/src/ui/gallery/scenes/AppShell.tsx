import { useEffect, useReducer, type ReactNode } from 'react';
import { Button } from '../../base/Button.tsx';
import { Icon } from '../../base/Icon.tsx';
import { Tag } from '../../base/Tag.tsx';
import { AppShell, type Stage } from '../../shell/AppShell.tsx';
import { Banner } from '../../shell/Banner.tsx';
import { stepRows } from '../../shell/bands.ts';
import { Header } from '../../shell/Header.tsx';
import { NavRail } from '../../shell/NavRail.tsx';
import { NetState, type NetStateName } from '../../shell/NetState.tsx';
import './AppShell.css';

// The spacing of a page. The values, the line and the weather are only stand-ins of the size of the real ones.
const press = { press: 'example', onPress: () => {} };
const places = [{ id: 'fly', name: 'Fly', icon: 'flight' }, { id: 'flows', name: 'Flows', icon: 'flows' }, { id: 'logbook', name: 'Logbook', icon: 'logbook' }, { id: 'settings', name: 'Settings', icon: 'settings' }];

const Lead = ({ label, children, unit, word }: { label?: string; children: ReactNode; unit?: string; word?: boolean }) => (
  <div className={`wl-lead-value wl-value-grid__lead${word ? ' wl-lead-value--word' : ''}`}>
    {label && <span className="wl-lead-value__label">{label}</span>}
    <span className="wl-lead-value__figure">{children}{unit && <> <span className="wl-lead-value__unit">{unit}</span></>}</span>
  </div>
);
const Small = ({ label, children, unit }: { label: ReactNode; children: ReactNode; unit?: string }) => (
  <div className="wl-value"><span className="wl-value__label">{label}</span><span className="wl-value__figure">{children}{unit && <span className="wl-value__unit">{unit}</span>}</span></div>
);
const Row = ({ children }: { children: ReactNode }) => <div className="wl-value-grid wl-value-grid--row">{children}</div>;
const Say = ({ tone, icon, children }: { tone?: string; icon?: string; children: string }) => (
  <p className="wl-sentence" role="status" data-tone={tone}>{icon && <Icon name={icon} />}<span className="wl-sentence__words">{children}</span></p>
);
const Box = ({ label, value, second, icon, need, open }: { label: string; value: string; second?: string; icon?: string; need?: boolean; open?: boolean }) => (
  <button aria-haspopup="listbox" type="button" className={`wl-select-box${icon ? ' wl-select-box--sign' : ''}`} data-need={need} aria-expanded={open ?? false}>
    {icon && <Icon name={icon} size={18} />}
    <span><span className="wl-select-box__label">{label}</span><span className="wl-select-box__value">{value}{second && <span className="wl-select-box__second">{second}</span>}</span></span>
    <span className="wl-select-box__arrow"><Icon name="chevron-down" size={18} /></span>
  </button>
);
/** A box with a list so long that it ends under the window's edge. */
const Open = () => (
  <div style={{ position: 'relative', display: 'grid' }}>
    <Box label="Flight" value="Choose" need open />
    <div className="g-list wl-popover">{Array.from({ length: 12 }, (_, i) => <button type="button" className="g-list__row" key={i}>XAMPLE{i + 1}, XEXA to XEXB</button>)}</div>
  </div>
);
const Boxes = ({ chosen, open }: { chosen?: boolean; open?: boolean }) => <>
  <Box label="Fly with" value="Example Air" second="Example" icon="ticket" />
  {open ? <Open /> : chosen ? <Box label="Flight" value="XAMPLE1" /> : <Box label="Flight" value="Choose" need />}
  <Box label="Aircraft" value="XX-AAA" second="XTWN" /><Box label="Off blocks" value="10:03Z" /><Box label="Network" value="Online" icon="globe" />
</>;
const Under = ({ facts }: { facts?: string }) => (
  <div className="wl-set-by">{facts && <p>Set by Example Air: <b className="wl-set-by__facts">{facts}</b></p>}<Button kind="link" {...press}>Events</Button></div>
);

/** The stops before the flight as they hang in the band, or the line of a flight in its middle. */
const Line = ({ stops, steps = 0 }: { stops?: string[]; steps?: number }) => {
  const small = innerWidth <= 700, shown = small ? stops?.slice(0, 3) : stops, y = small ? 40 : 52;
  return <>
    <svg className="g-line" role="img" aria-label="The flight as one line">
      <line x1="0" x2="100%" y1={shown ? y : '40%'} y2={shown ? y : '40%'} stroke="currentColor" strokeWidth="2" strokeDasharray="1 8" strokeLinecap="round" />
      {shown?.map((name, i) => {
        const x = `${((i + 0.5) / shown.length) * 100}%`;
        return <g key={name}><circle cx={x} cy={y} r="15" fill="var(--wl-color-ground)" stroke="currentColor" strokeWidth="2" /><text className="g-line__name" x={x} y={y + 37}>{name}</text><text className="g-line__name" x={x} y={y + 55}>Example</text></g>;
      })}
    </svg>
    {steps > 0 && (
      <ol className="g-hang wl-steps-under" style={{ left: '30%', top: y + 72 }}>
        {Array.from({ length: steps }, (_, i) => <li className="wl-steps-under__step" key={i} data-state={i < 2 ? 'done' : undefined}><span className="wl-steps-under__tick" />Step {i + 1} of the plan</li>)}
      </ol>
    )}
  </>;
};
const Weather = ({ code, two, event }: { code: string; two?: boolean; event?: boolean }) => (
  <div className={`wl-weather-block${two ? ' wl-weather-block--two' : ''}`}>
    {event && <p className="wl-weather-block__event" style={{ minHeight: 44 }}>Event: Example Morning</p>}
    <p className="wl-weather-block__head"><Icon name="weather-sun" /><span className="wl-weather-block__name">{code}, dry</span></p>
    <p className="wl-weather-block__times"><b className="wl-weather-block__time">11:50</b><span className="wl-weather-block__word">local</span><b>09:50Z</b><span className="wl-weather-block__word">now</span></p>
    <p className="wl-weather-block__report"><span className="wl-weather-block__cell">090° 8 kt, 3 across</span><br /><span className="wl-weather-block__cell">over 10 km</span><span className="wl-weather-block__cell">clear</span></p>
    <p className="wl-weather-block__more"><span className="wl-weather-block__cell">07, ILS</span><span className="wl-weather-block__cell">QNH 1013</span><span className="wl-weather-block__cell">ATIS C</span></p>
  </div>
);
const Both = ({ first, event }: { first?: boolean; event?: boolean }) => <><Weather code="XEXA" event={event} />{!first && innerWidth > 700 && <Weather code="XEXB" event={event} />}</>;
const between = <p className="wl-between"><span className="wl-between__way">190 nm</span><span className="wl-between__time">about 0:40 h</span></p>;
const cities = <><div className="g-drawing g-drawing--left" /><div className="g-drawing g-drawing--right" /></>;
const STOPS = ['Book', 'Plan', 'File', 'Start', 'Connect', 'Off blocks'];

const cruise = (): Stage => ({
  values: (
    <div className="wl-value-grid">
      <Lead label="To go" unit="nm">104</Lead>
      <Small label={<>Level <Tag>STD</Tag></>}>FL250</Small><Small label="IAS" unit="kt, M .70">280</Small><Small label="Ground speed" unit="kt">442</Small>
      <Small label="Wind" unit="kt">30</Small><Small label="Fuel" unit="kg">3,180</Small><Small label="Landing" unit="Z">10:39</Small>
    </div>
  ),
  sentence: <Say tone="caution" icon="turbulence">Severe turbulence near XAAAC in about 5 min.</Say>,
  atc: (
    <div className="wl-value wl-value--call"><span className="wl-value__label"><Icon name="atc-control" size={18} />Example Control, likely</span><span className="wl-value__figure">126.700</span></div>
  ),
  next: <div className="wl-value"><span className="wl-value__next"><b className="wl-value__frequency">124.200</b>XEXB Approach, 14 min</span></div>,
  actions: <Button kind="quiet" icon="coffee" {...press}>Step away</Button>,
  line: <Line />, foot: <>{innerWidth > 700 && <span />}<Weather code="XEXB" two /></>,
});
const title = <Row><Lead word>XEXA to XEXB</Lead></Row>;
const ready = (): Stage => ({
  before: true, values: title, sentence: <Say>Ready.</Say>, actions: <Button icon="play" {...press}>Dispatch</Button>, boxes: <Boxes chosen />, set: <Under facts="142 passengers, FL250, alternate XEXC" />,
  line: <Line stops={STOPS} />, foot: <Both />, between, pictures: cities,
});
const first = (open: boolean): Stage => ({
  before: true, boxes: <Boxes open={open} />, set: <Under />, line: <Line stops={STOPS} />, foot: <Both first />, pictures: cities,
  values: <><p className="wl-sentence wl-sentence--ask">Hi, where do you want to go today?</p><Row><Lead word>XEXA to <input className="wl-lead-value__field" placeholder="where?" aria-label="Where to" /></Lead></Row></>,
});
const stages: Record<string, () => Stage> = {
  ready, cruise, first: () => first(false), box: () => first(true),
  planning: () => ({
    before: true, values: <Row><Lead word>Planning</Lead><Small label="Off blocks" unit="Z">10:03</Small><Small label="Aircraft">XX-AAA</Small><Small label="Network">Online</Small></Row>,
    sentence: <p className="wl-sentence" role="status" data-tone="turn"><Tag tone="turn">Your turn</Tag><Icon name="hand" /><span className="wl-sentence__words">The planner wants to know you are human. Tick the box on its page.</span></p>,
    actions: <Button {...press}>Open the page<Icon name="external" size={18} /></Button>, line: <Line stops={STOPS} steps={stepRows(innerWidth, innerHeight)} />, foot: <Both event />, between: innerWidth > 900 && between, pictures: cities,
  }),
  // A dialog's dim ground and a sheet, opened by a part in the line's band.
  sheet: () => ({ ...ready(), line: <><Line stops={STOPS} /><div className="wl-scrim" data-dim="true" /><div className="wl-bottom-sheet" role="dialog" aria-label="Example"><p className="wl-bottom-sheet__title">A sheet of the page</p><Button kind="quiet" {...press}>Close</Button></div></> }),
  nosim: () => ({ values: <Row><Lead word>XEXA to XEXB</Lead><Small label="Off blocks" unit="Z">10:03</Small></Row>, sentence: <Say icon="plug">Sim not connected.</Say>, line: <Line /> }),
};

export const views = ['ready', 'first', 'box', 'planning', 'cruise', 'nosim', 'sheet', 'page'];

export default function Scene({ view = 'ready' }: { view?: string }) {
  // The stand-ins look at the window's size, and the pictures are taken in one page of many sizes.
  const [, again] = useReducer((n: number) => n + 1, 0);
  useEffect(() => {
    addEventListener('resize', again);
    return () => removeEventListener('resize', again);
  }, []);
  const net = (state: NetStateName, text: string, short?: string) => <NetState state={state} text={text} short={short} {...press} />;
  const flying = view === 'cruise', bare = view === 'first' || view === 'box';
  const frame = {
    place: 'pc' as const,
    nav: <NavRail places={places} value={view === 'page' ? 'settings' : 'fly'} onPick={() => {}} press="example" label="Places" mark="wayPoint" more={{ text: 'More', ...press }} />,
    header: (
      <Header callsign={bare ? undefined : 'XAMPLE1'} route={bare ? undefined : <><b>XEXA</b> to <b>XEXB</b></>} meta={bare ? undefined : 'Example Air, XTWN'} clock={flying ? '10:20Z' : '09:50Z'}
        net={flying ? net('online', 'Online') : net('notYet', 'Not online yet', 'Not online')} outs={flying ? [{ text: 'Charts', ...press }, { text: 'Radar', press: 'radar', onPress: () => {} }] : []} />
    ),
  };
  if (view !== 'page') return <AppShell {...frame} stage={stages[view]()} />;
  return (
    <AppShell {...frame} banner={<Banner icon="refresh" text="The new version is ready." actions={[{ text: 'Restart now', ...press }]} />} sky={<div className="wl-sky-ground"><div className="g-ground" /></div>}>
      {Array.from({ length: 40 }, (_, i) => <p key={i} style={{ padding: '8px 0' }}>Row {i + 1} of a page that is longer than the window</p>)}
    </AppShell>
  );
}

/** The bands stand in their order and at their places, and only the page inside the shell scrolls. */
export function check(view = 'ready'): string[] {
  const wrong: string[] = [], box = (name: string) => document.querySelector(`.wl-app-shell__${name}`)?.getBoundingClientRect();
  const rail = innerWidth > 700, nav = box('nav')!, main = document.querySelector('main')!, pad = parseFloat(getComputedStyle(document.documentElement).getPropertyValue('--wl-space-page'));
  if (rail ? nav.left !== 0 || nav.width !== 88 || nav.height !== innerHeight : nav.left !== 0 || nav.bottom !== innerHeight || nav.width !== innerWidth) wrong.push('the places do not stand at the edge');
  if (view === 'sheet') {
    // It lies over every place, and only over there is a press its own.
    for (const place of document.querySelectorAll('.wl-nav-rail__place')) {
      const { left, top, width, height } = place.getBoundingClientRect();
      if (width && !document.elementFromPoint(left + width / 2, top + height / 2)?.matches('.wl-scrim, .wl-bottom-sheet, .wl-bottom-sheet *')) wrong.push(`"${place.textContent}" can be pressed beside the sheet`);
    }
    return wrong;
  }
  // Nothing of the page lies on a place.
  for (const place of document.querySelectorAll('.wl-nav-rail__place')) {
    const { left, top, width, height } = place.getBoundingClientRect();
    if (width && !place.contains(document.elementFromPoint(left + width / 2, top + height / 2))) wrong.push(`"${place.textContent}" is covered`);
  }
  // No ground and no frame of their own.
  for (const name of ['nav', 'main', 'head', 'stage', 'top', 'line', 'foot']) {
    const part = document.querySelector(`.wl-app-shell__${name}`), style = part && getComputedStyle(part);
    if (style && (style.backgroundColor !== 'rgba(0, 0, 0, 0)' || style.borderStyle !== 'none')) wrong.push(`${name} has a ground or a frame`);
  }
  if (view === 'page' || view === 'box') {
    if (main.scrollHeight <= main.clientHeight && (view === 'page' || innerHeight < 1000)) wrong.push('the page inside does not scroll');
    main.scrollTop = 1e6;
    const last = [...main.querySelectorAll(view === 'page' ? 'p' : '.g-list__row')].at(-1)!.getBoundingClientRect();
    if (last.bottom > main.getBoundingClientRect().bottom + 0.5) wrong.push('its end is not reached');
    main.scrollTop = 0;
    if (view === 'page') return wrong;
  }
  const [values, said, form, side, line, foot, airports, pictures, way] = ['values', 'said', 'form', 'side', 'line', 'foot', 'airports', 'pictures', 'between'].map(box);
  const order = [values, said, form, rail && !document.querySelector('.wl-app-shell__side--atc') ? undefined : rail && innerWidth > 1160 ? undefined : side, line].filter((b) => b !== undefined);
  order.forEach((b, i) => { if (i && b.top < order[i - 1].bottom - 0.5) wrong.push(`band ${i + 1} begins at ${b.top}, over the end of the one before at ${order[i - 1].bottom}`); });
  if (main.querySelector('.wl-app-shell__said, .wl-app-shell__values')?.className === 'wl-app-shell__values' && said) wrong.push('the sentence is not read first');
  if (line!.left !== (rail ? 88 : 0) || line!.right !== innerWidth) wrong.push(`the line goes from ${line!.left} to ${line!.right}`);
  if (form && line!.top - order.at(-2)!.bottom > 0.5) wrong.push('the line does not stand right under the form');
  if (pictures && (pictures.left !== 0 || pictures.right !== innerWidth || Math.abs(pictures.bottom - foot!.bottom) > 0.5)) wrong.push('the drawings do not go to the edge');
  if (airports?.height && Math.abs(airports.left - (rail ? 88 : 0) - pad) > 0.5) wrong.push('the weather does not stand at the edge of the page');
  if (airports?.height && way && innerWidth <= 900 && (way.bottom > airports.top - 20 || way.top < line!.bottom)) wrong.push('the distance has no room between the line and the weather');
  const [call, next] = ['.wl-app-shell__call > .wl-value--call', '.wl-app-shell__call .wl-value__next'].map((s) => document.querySelector(s)?.getBoundingClientRect());
  if (call && next && innerWidth > 900 && innerWidth <= 1160 && next.left < call.right) wrong.push('the next frequency does not stand beside the call');
  // All of it is there without scrolling, but for the first screen with its list open.
  if (view !== 'box' && main.scrollHeight > main.clientHeight) wrong.push(`${main.scrollHeight - main.clientHeight} px are cut off`);
  const steps = document.querySelector('.wl-steps-under')?.getBoundingClientRect();
  if (steps && airports && steps.bottom > airports.top) wrong.push(`${stepRows(innerWidth, innerHeight)} steps end at ${steps.bottom}, the weather begins at ${airports.top}`);
  // More would fit there upright, but no action has so many.
  if (steps && airports && (innerWidth !== 800) && airports.top - steps.bottom >= 2 * 28) wrong.push(`${airports.top - steps.bottom} px are free under the steps`);
  return wrong;
}
