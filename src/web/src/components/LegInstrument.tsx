import type { ReactNode } from 'react';
import type { Ends } from '../flightPage.ts';
import type { Instrument, OpenLeg, Service } from '../openLeg.ts';
import { altitudeText, formatNumber } from '../viewModel.ts';
import { AircraftShape } from './AircraftShape.tsx';
import { FlipNumber } from './FlipNumber.tsx';
import { SkylineIn } from './Skyline.tsx';
import { SpeedTape } from './SpeedTape.tsx';

type Of<K extends Instrument['kind']> = Extract<Instrument, { kind: K }>;

const T = ({ x, y, strong, mono, number, end, middle, children }: {
  x: number; y: number; strong?: boolean; mono?: boolean; number?: boolean; end?: boolean; middle?: boolean; children: ReactNode;
}) => (
  <text className={['ol-g-t', strong && 'ol-g-t--strong', mono && 'ol-g-mono', number && 'ol-g-number'].filter(Boolean).join(' ')}
    x={x} y={y} textAnchor={end ? 'end' : middle ? 'middle' : undefined}>{children}</text>
);

const Sign = ({ name, x, y, size }: { name: string; x: number; y: number; size: number }) => (
  <use className={name === 'check' ? 'ol-g-check' : 'ol-g-icon'} href={`#i-${name}`} x={x} y={y} width={size} height={size} />
);

/** Where the wind comes from, clockwise from straight up; the arrow points the way it blows. */
const Wind = ({ from, x, y, words, at }: { from: number; x: number; y: number; words: string; at: number }) => (
  <>
    <g transform={`translate(${x} ${y}) rotate(${from})`}>
      <g className="ol-a-drift"><path className="ol-g-wind" d="M0-24V16m-6-9 6 9 6-9" /></g>
    </g>
    <T x={x} y={at} middle>{words}</T>
  </>
);

const level = (ft: number) => {
  const t = altitudeText(ft, ft)!;
  return [t.text, t.unit].filter(Boolean).join(' ');
};
/** A name from the plan, short enough for its place. */
const short = (ident: string) => (ident.length > 8 ? `${ident.slice(0, 7)}…` : ident);

/** Where a service at work shows itself on the aircraft: the truck under it, the holds, the door. */
const working: Record<Service['id'], ReactNode> = {
  fuel: <Sign name="fuel-truck" x={3} y={70} size={22} />,
  cargo: <Sign name="briefcase" x={44} y={77} size={15} />,
  boarding: <Sign name="passengers" x={171} y={28} size={18} />,
};

/** One service: how much of how much, or its state in a word, over its bar. Only a count fills the bar; one at work without a count moves, and its track is empty once the reading is old. */
function ServiceLine({ s, at, still }: { s: Service; at: number; still: boolean }) {
  const y = 100 + 37 * at;
  const busy = s.state === 'running' || s.state === 'called';
  const bar = { x: 32, y: y + 21, height: 6 };
  // The count gets all the room its name leaves.
  const left = s.id === 'boarding' ? 104 : 72;
  return (
    <g className="ol-sv" data-state={s.state}>
      {s.state === 'running' && working[s.id]}
      <Sign name={s.icon} x={8} y={y + 2} size={16} />
      <T x={32} y={y + 14}>{s.name}</T>
      {s.state === 'done' ? <rect className="ol-g-done" {...bar} width="248" rx="3" />
        : !busy ? <line className="ol-g-tocome" x1="32" y1={y + 24} x2="280" y2={y + 24} /> : (
          <>
            <rect className="ol-g-tape" {...bar} width="248" rx="3" />
            {s.share !== null ? <rect className="ol-g-fill ol-a-grow" {...bar} width={Math.floor(s.share * 2480) / 10} rx="3" />
              : s.state === 'running' && !still && <svg {...bar} width="248"><rect className="ol-g-fill ol-a-run" width={__TABLET__ ? '248' : '64'} height="6" rx="3" /></svg>}
          </>
        )}
      {/* The check is the word: a done service shows no 'Done' beside it. The picture's label still says it. */}
      {s.state === 'done' ? <Sign name="check" x={266} y={y + 2} size={14} />
        : !s.count ? <T x={280} y={y + 14} strong={busy} end>{s.word}</T> : (
          <foreignObject x={left} y={y} width={280 - left} height="20">
            <div className="ol-count">
              <FlipNumber text={s.count.now} still={still} />
              {s.count.plan === null ? s.count.unit && <span>{s.count.unit}</span>
                : <><span>of {s.count.plan}{s.count.unit && ` ${s.count.unit}`}</span><span className="wp-vital__flag">plan</span></>}
            </div>
          </foreignObject>
        )}
    </g>
  );
}

/** The departure's city behind the aircraft at the stand, the arrival's once parked; the terminal and its jetway in front. */
function Stand({ view, type, ends, still }: { view: Of<'stand'>; type: string | null; ends: Ends; still: boolean }) {
  const g = view.parked ? 142 : 92;
  return (
    <>
      <SkylineIn code={view.parked ? ends.to : ends.from} x={0} ground={g} width={204} />
      <path className="ol-g-mass" d={`M204 ${g}V${g - 52}a10 10 0 0 1 10-10H280V${g}Z`} />
      <line className="ol-g-lights" x1="212" y1={g - 46} x2="276" y2={g - 46} />
      <line className="ol-g-lights" x1="212" y1={g - 14} x2="276" y2={g - 14} />
      <rect className="ol-g-mass" x="150" y={g - 44} width="56" height="11" rx="5" />
      <line className="ol-g-post" x1="160" y1={g - 33} x2="160" y2={g} />
      <line className="ol-g-ground" x1="8" y1={g} x2="280" y2={g} />
      {view.aircraft && <g className="ol-a-settle"><AircraftShape type={type} place={view.parked ? 'parked' : 'stand'} x={99} y={g} grounded /></g>}
      {view.services.map((s, i) => <ServiceLine s={s} at={i} still={still} key={s.id} />)}
    </>
  );
}

function Runway({ view, type, letterAt }: { view: Of<'runway'>; type: string | null; letterAt: string | null }) {
  const { runway, outline, wind } = view;
  const plan = outline ? '' : undefined;
  if (!view.landing) {
    return (
      <>
        <rect className="ol-g-rwy" data-plan={plan} x="126" y="14" width="48" height="190" rx="8" />
        <line className="ol-g-keys" x1="133" y1="195" x2="169" y2="195" />
        <line className="ol-g-centre" x1="150" y1="26" x2="150" y2="158" />
        <line className="ol-g-ground" x1="96" y1="182" x2="126" y2="182" />
        {runway && <><rect className="ol-g-sign" x="42" y="164" width="54" height="36" rx="10" /><T x={69} y={189} strong mono number middle>{runway}</T></>}
        <path className="ol-g-wind ol-g-go" d="M150 64V30m-6 9 6-9 6 9" />
        {wind !== null && <Wind from={wind} x={228} y={92} words="Wind" at={136} />}
      </>
    );
  }
  return (
    <>
      <rect className="ol-g-rwy" data-plan={plan} x="84" y="10" width="52" height="120" rx="8" />
      <line className="ol-g-keys" x1="91" y1="121" x2="131" y2="121" />
      <line className="ol-g-centre" x1="110" y1="22" x2="110" y2="84" />
      {runway && <T x={110} y={112} strong mono number middle>{runway}</T>}
      {view.letter ? (
        <>
          <rect className="ol-g-letter" x="146" y="14" width="44" height="44" rx="12" />
          <T x={168} y={46} strong mono number middle>{view.letter}</T>
          <T x={198} y={32}>ATIS</T>
          {letterAt && <T x={198} y={48}>{letterAt}</T>}
        </>
      ) : outline && runway && (
        <>
          <T x={146} y={30} strong>{"The plan's runway"}</T>
          {view.note && <T x={146} y={46}>{view.note}</T>}
        </>
      )}
      <line className="ol-g-centre" x1="110" y1="136" x2="110" y2="184" />
      {view.aircraft && <g className="ol-a-near"><AircraftShape type={type} place="above" x={110} y={204} /></g>}
      {wind !== null && <Wind from={wind} x={212} y={140} words={view.surface ? 'Surface wind' : 'Wind at your height'} at={184} />}
    </>
  );
}

function Climb({ view, type }: { view: Of<'climb'>; type: string | null }) {
  const { nowFt, hereFt, topFt } = view;
  // Without a plan the tape ends at the next full 10,000 ft over the aircraft.
  const top = Math.max(topFt ?? (Math.floor((nowFt ?? 0) / 10000) + 1) * 10000, nowFt ?? 0, hereFt ?? 0, 1000);
  const at = (ft: number) => Math.round((206 - (Math.max(0, ft) / top) * 176) * 10) / 10;
  const ticks = Array.from({ length: Math.floor((top - 1) / 5000) }, (_, i) => (i + 1) * 5000);
  const here = hereFt === null ? null : at(hereFt);
  // Kept clear of the cruise level's own words at the top of the tape.
  const label = here === null ? 0 : Math.max(here + 2, 46);
  const y = nowFt === null ? null : at(nowFt);
  return (
    <>
      <rect className="ol-g-tape" x="126" y="30" width="12" height="176" rx="6" />
      {y !== null && <rect className="ol-g-fill ol-a-rise" x="126" y={y} width="12" height={206 - y} rx="6" />}
      {ticks.map((ft) => <line className="ol-g-tick" x1="116" y1={at(ft)} x2="124" y2={at(ft)} key={ft} />)}
      {topFt !== null && (
        <>
          <line className="ol-g-plan" x1="60" y1={at(topFt)} x2="240" y2={at(topFt)} />
          <T x={116} y={at(topFt) - 7} strong mono end>{level(topFt)}</T>
          <T x={148} y={at(topFt) - 7}>cruise level, plan</T>
        </>
      )}
      {here !== null && hereFt !== topFt && (
        <>
          <line className="ol-g-mark" x1="110" y1={here} x2="126" y2={here} />
          {/* In feet the figure is long: its unit goes to the line below, clear of the speed. */}
          <T x={104} y={label} strong mono end>{level(hereFt!).replace(/ ft$/, '')}</T>
          <T x={104} y={label + 15} end>{level(hereFt!).endsWith(' ft') ? 'ft, plan' : 'plan'}</T>
        </>
      )}
      {y !== null && (
        <g className="ol-a-climb">
          <line className="ol-g-flown" x1="138" y1={y} x2="160" y2={y} />
          <AircraftShape type={type} place="climb" x={196} y={y} pitch={8} />
        </g>
      )}
    </>
  );
}

function Route({ view, type }: { view: Of<'route'>; type: string | null }) {
  const all = [...view.marks, ...(view.end ? [view.end] : [])];
  const far = Math.max(1, ...all.map((m) => m.nm));
  const at = (nm: number) => Math.round((194 - (Math.max(0, nm) / far) * 166) * 10) / 10;
  // Names too close together would lie on each other: the nearer one stays.
  let last = Infinity;
  const end = view.end ? at(view.end.nm) : null;
  const shown = view.marks.filter((m) => {
    const y = at(m.nm);
    if (last - y < 16 || (end !== null && y - end < 16)) return false;
    last = y;
    return true;
  });
  return (
    <>
      <line className="ol-g-plan" x1="118" y1="194" x2="118" y2="28" />
      {view.warned && view.warned.fromNm < far && <line className="ol-g-warn" x1="118" y1={at(view.warned.fromNm)} x2="118" y2={at(Math.min(far, view.warned.toNm))} />}
      <g className="ol-a-slide">
        {shown.map((m) => (
          <g key={m.ident}>
            <line className="ol-g-mark" x1="113" y1={at(m.nm)} x2="123" y2={at(m.nm)} />
            <T x={134} y={at(m.nm) + 4} strong>{short(m.ident)}</T>
            <T x={280} y={at(m.nm) + 4} end>{`${formatNumber(m.nm)} nm${m.minutes === null ? '' : ` · ${Math.max(1, Math.round(m.minutes))} min`}`}</T>
          </g>
        ))}
        {end !== null && <><circle className="ol-g-gate" cx="118" cy={end} r="5" /><T x={134} y={end + 4} strong>{view.end!.ident}</T></>}
      </g>
      <AircraftShape type={type} place="above" x={118} y={206} />
      {view.wind !== null && <Wind from={view.wind} x={84} y={104} words="Wind" at={140} />}
    </>
  );
}

function Path({ view, type }: { view: Of<'path'>; type: string | null }) {
  const { levels } = view;
  const aircraft = <g className="ol-a-settle"><AircraftShape type={type} place="descent" x={levels.length ? 100 : 160} y={levels.length ? 46 : 116} pitch={-3} /></g>;
  if (!levels.length) return aircraft;
  const far = Math.max(1, levels.at(-1)!.nm);
  const high = Math.max(view.nowFt ?? 0, ...levels.map((l) => l.ft), 1000);
  const x = (nm: number) => Math.round(100 + (nm / far) * 140);
  const y = (ft: number) => Math.round(206 - (Math.max(0, ft) / high) * 144);
  // The plan's line starts under the aircraft, at the slope the next levels have, as far as two of them tell it.
  const slope = levels.length > 1 && levels[1].nm > levels[0].nm ? (levels[0].ft - levels[1].ft) / (levels[1].nm - levels[0].nm) : 0;
  const start = Math.max(60, y(Math.min(high, levels[0].ft + slope * levels[0].nm)));
  return (
    <>
      <polyline className="ol-g-plan" points={[`100,${start}`, ...levels.map((l) => `${x(l.nm)},${y(l.ft)}`)].join(' ')} />
      {levels.map((l) => <circle className="ol-g-dot" cx={x(l.nm)} cy={y(l.ft)} r="4" key={l.ident} />)}
      <line className="ol-g-plan" x1="196" y1="20" x2="222" y2="20" />
      <T x={274} y={24} end>the plan</T>
      {levels.map((l, i) => {
        const last = i === levels.length - 1;
        const [tx, ty] = last ? [274, Math.min(y(l.ft) + 20, 212)] : [x(l.nm) + 10, Math.max(y(l.ft) - 20, 66)];
        return (
          <g key={l.ident}>
            <T x={tx} y={ty} strong end={last}>{short(l.ident)}</T>
            <T x={tx} y={ty + 14} end={last}>{`${level(l.ft)} · ${formatNumber(l.nm)} nm`}</T>
          </g>
        );
      })}
      {aircraft}
    </>
  );
}

/** The picture of the open leg. It is decoration with a full description: everything in it stands in its label. */
export function LegInstrument({ instrument, ends, type, letterAt }: {
  instrument: NonNullable<OpenLeg['instrument']>; type: string | null;
  /** The two ends of the flight: the stand draws the city it is at. */
  ends: Ends;
  /** When the ATIS whose letter it shows was made. */
  letterAt: string | null;
}) {
  const { view, label, ias, mach, faint } = instrument;
  const height = view.kind === 'stand' && !view.parked ? 212 : 232;
  return (
    <div className="ol-instr" data-faint={faint ? '' : undefined}>
      <svg className="ol-instr__svg" role="img" aria-label={label} width="280" height={height} viewBox={`0 0 280 ${height}`} focusable="false">
        {view.kind === 'stand' ? <Stand view={view} type={type} ends={ends} still={faint} /> : view.kind === 'runway' ? <Runway view={view} type={type} letterAt={letterAt} />
          : view.kind === 'climb' ? <Climb view={view} type={type} /> : view.kind === 'route' ? <Route view={view} type={type} /> : <Path view={view} type={type} />}
        {ias !== null && <SpeedTape ias={ias} mach={mach} />}
      </svg>
    </div>
  );
}
