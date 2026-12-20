import { useEffect, useState, type MouseEvent, type KeyboardEvent, type PointerEvent } from 'react';
import { screenStage, stageSlug } from '../flightScreen.ts';
import { fieldAltitude, GROUND, levelLines, markPlace, nextPlace, paths, probeAt, scale, timeAt, xOf, yOf, type Scale } from '../profile.ts';
import { eventTime, planDrawing } from '../planProfile.ts';
import type { Figures, Interruption, PlanFix, PlanTimes, Profile, ProfilePoint, Snapshot, StageId, Start, UpcomingFix } from '../state.ts';
import { gearDown, pitchFor, shapeOf, stagePlane, stand } from '../stagePlane.ts';
import { drawingText, types } from '../wallpaperArt.ts';
import { PlanMarks, PlanSummaryText } from './PlanMarks.tsx';
import { altitudeText, formatNumber, formatTime, hasPlan } from '../viewModel.ts';
import { usePopup } from '../usePopups.ts';
import { Icon } from './Icon.tsx';
import { AirportName } from './AirportSuggest.tsx';

export interface ProbeState { time: number; pinned: boolean }

const STARS = [[6, 9], [19, 30], [31, 7], [47, 26], [58, 11], [69, 29], [83, 8], [94, 22]];
const AIRCRAFT = [
  'M-15.5 -0.9 6.5 -2.6C11 -2.7 14.6 -1.4 16 0.5 14.8 2.2 11.5 2.9 7.5 2.9H-9.5C-12.5 2.9-14.6 1.6-15.5-0.9Z',
  'M-15.2-1-18.2-8.6H-14.6L-8.6-1.6Z',
  'M-9.5 0.4-16.4 -0.9-17 0.3-12 1.7Z',
  'M1.5 1.6-6.2 7.2H-3.4L6.4 1.6Z',
  'M-2.2 4.1H1.9A1.25 1.25 0 0 1 1.9 6.6H-2.2Z',
];
const MINUTE = 60000;
const percent = (n: number) => `${Math.round(n * 100) / 100}%`;

/** The words come from what was read, never from the drawn height: that is measured from the departure field. */
function level(pressure: number | null, altitude: number | null, onGround: boolean | null): string {
  if (onGround) return 'on the ground';
  const shown = altitudeText(pressure, altitude === null ? null : Math.round(altitude / 100) * 100);
  return shown ? [shown.text, shown.unit].filter(Boolean).join(' ') : 'height not recorded';
}

const Skyline = () => (
  <div className="wp-profile__art" aria-hidden="true">
    <svg className="wp-skyline" viewBox="0 0 400 120" preserveAspectRatio="xMaxYMax slice" focusable="false"><use href="#sky-airfield" /></svg>
  </div>
);

const EmptyCap = ({ name, line }: { name: string; line: string }) => (
  <p className="wp-profile__cap-empty"><span className="wp-profile__block-name">{name}</span><span className="wp-profile__block-delta">{line}</span></p>
);

const Block = ({ name, time, line }: { name: string; time: string; line: string }) => (
  <p className="wp-profile__block">
    <span className="wp-profile__block-line">
      <span className="wp-profile__block-name">{name}</span> <span className="wp-profile__block-time">{time}</span>
    </span>
    <span className="wp-profile__block-delta">{line}</span>
  </p>
);

type Screen = ReturnType<typeof screenStage>;

// Drawings read before, so that a strip that comes back has its shape at once.
const drawings = new Map<string, string>();

/** The booked type's drawing: null for no known type, while it loads and when it did not load. */
function useShape(type: string | null, loader: typeof drawingText) {
  const plane = stagePlane(type, types);
  const file = plane?.file;
  const [, setRead] = useState<string | null>(null);
  useEffect(() => {
    if (file === undefined || drawings.has(file)) return;
    let stale = false;
    loader(file).then((text) => {
      drawings.set(file, text);
      if (!stale) setRead(file);
    }, () => {});
    return () => { stale = true; };
  }, [file, loader]);
  const drawing = file === undefined ? undefined : drawings.get(file);
  return plane && drawing ? { ...plane, drawing } : null;
}

const Shape = ({ shape, stage, grounded }: { shape: NonNullable<ReturnType<typeof useShape>>; stage: StageId | null; grounded: boolean }) => {
  const { markup, lowest } = shapeOf(shape.drawing, gearDown(stage, grounded));
  return <g transform={stand(shape.scale, lowest, pitchFor(stage, grounded), grounded)} dangerouslySetInnerHTML={{ __html: markup }} />;
};

/** The strip of the flight in the sim: the chart, told what the screen is doing now. */
export function ProfileStrip({ snapshot, type, lost, probe, onProbe, onRecord, loader }: {
  snapshot: Snapshot; type: string | null; loader?: typeof drawingText; lost: boolean; probe: ProbeState | null; onProbe: (probe: ProbeState | null) => void; onRecord: (from: HTMLElement) => void;
}) {
  const { flight, now, sim } = snapshot;
  const screen = screenStage(snapshot);
  const quiet = lost || (sim.state === 'noData' && sim.lastSampleAt !== null) || sim.state === 'paused';
  // The strip stays empty until a plan that is tonight's is picked: one with other airports draws nothing.
  const differs = screen === 'prepare' && !!flight?.checks?.some((c) => c.id === 'tonights' && c.state === 'differs');
  // Nor does that plan's type pick the plane's shape.
  const source = flight?.values?.aircraftType?.source;
  const shown = differs && source !== 'pilot' && source !== 'booking' ? null : type;
  return (
    <ProfileChart form="live" type={shown} loader={loader} figures={flight?.figures ?? null} profile={flight?.profile ?? null} end={now} screen={screen}
      start={flight?.start ?? null} startedAt={flight?.startedAt ?? null} interruption={flight?.interruption ?? null}
      plan={differs ? null : flight?.plan ?? null} next={flight?.place && !('cantTell' in flight.place) ? flight.place.next : null}
      topOfClimbAt={flight?.stages.find((e) => e.id === 'cruise')?.at ?? null} topOfDescentAt={flight?.stages.find((e) => e.id === 'descent')?.at ?? null}
      lastStage={flight?.stages.at(-1)?.id ?? null} quiet={quiet} flying={!!flight} probe={probe} onProbe={onProbe} onRecord={onRecord} />
  );
}

/** The chart from recorded figures and profile, up to `end`. The debrief form is the On stand one with level lines. */
export function ProfileChart({
  form, figures, profile, end, screen, start, startedAt, interruption, lastStage, quiet, flying, probe, onProbe, onRecord,
  plan = null, next: nextFix = null, topOfClimbAt = null, topOfDescentAt = null, type = null, loader = drawingText,
}: {
  form: 'live' | 'debrief'; figures: Figures | null; profile: Profile | null; end: string; screen: Screen; start: Start | null;
  startedAt: string | null; interruption: Interruption | null; lastStage: StageId | null; quiet: boolean; flying: boolean;
  probe: ProbeState | null; onProbe: (probe: ProbeState | null) => void; onRecord?: (from: HTMLElement) => void;
  plan?: { from: string; to: string; times: PlanTimes; fixes: PlanFix[] } | null; next?: UpcomingFix | { ident: string; distanceNm: number; minutes: number | null } | null;
  topOfClimbAt?: string | null; topOfDescentAt?: string | null;
  /** The booked type, for the plane's shape; the general plane without one. */
  type?: string | null; loader?: typeof drawingText;
}) {
  const popups = usePopup();
  const shape = useShape(type, loader);
  const debrief = form === 'debrief';
  const points = profile?.points ?? [];
  const gaps = profile?.gaps ?? [];
  const last: ProfilePoint | undefined = points.at(-1);
  // A SimBrief flight without its plan yet: the destination is the one typed.
  const awaiting = !debrief && !plan && hasPlan(start?.scenario) && screen === 'prepare';
  const arrival = plan?.to ?? (awaiting ? start?.to : null) ?? null;
  const stage: StageId | null = screen !== 'unknown' && screen !== 'resume' ? screen
    : interruption?.stageBefore ?? lastStage;

  const openGap = !!interruption && !interruption.recordingSince && !!last;
  const onStand = screen === 'onStand';
  // The newest point is not the aircraft now.
  const silent = !onStand && quiet;
  const drawing = plan ? planDrawing(plan.times, plan.fixes, {
    off: figures?.offBlocksAt ?? null, to: figures?.takeOffAt ?? null, toc: topOfClimbAt, tod: topOfDescentAt, ld: figures?.landedAt ?? null,
    on: onStand ? figures?.onBlocksAt ?? null : null,
  }, stage, end, fieldAltitude(points)) : null;
  const parked = screen === 'prepare' || !last;
  const state = parked ? (drawing ? 'plan' : 'empty') : openGap ? 'open-gap' : silent ? 'silent'
    : gaps.length ? 'gap' : drawing ? 'flight' : 'no-plan';
  const s: Scale = drawing?.scale
    ?? scale({ offBlocksAt: figures?.offBlocksAt ?? null, onBlocksAt: onStand ? figures?.onBlocksAt ?? null : null, points }, end);

  // Where it is drawn when the height can't be told: where it was last known. No words come from this.
  const drawnHeight = (until: number) => [...points].reverse().find((p) => p.heightFt !== null && Date.parse(p.at) <= until)?.heightFt ?? 0;
  const height = drawnHeight(Infinity);
  const acX = parked ? 1.3 : xOf(Math.min(Date.parse(last!.at), s.to), s);
  const acY = parked ? GROUND : yOf(height);
  const grounded = parked || last!.onGround === true || stage === 'taxiOut' || stage === 'taxiIn' || onStand;
  const stale = state === 'silent' || state === 'open-gap';
  const inFlight = !stale && !interruption && (screen === 'climb' || screen === 'cruise' || screen === 'descent' || screen === 'approach');
  const next = nextPlace(acX, height);
  // The words beside the aircraft leave room for half the general plane, 17 px: a longer shape pushes them on by the rest.
  const longer = shape && Math.max(0, shape.length / 2 - 17);
  const nextDx = longer ? (next.anchor === 'start' ? longer : -longer) : undefined;
  const mark = drawing ? null : state === 'empty' ? { x: 50, y: GROUND - 14, anchor: 'middle' as const }
    : state === 'no-plan' && !onStand ? markPlace(acX, height, grounded) : null;

  // Recorded gaps, and the open one while the flight is interrupted.
  const shownGaps = [
    ...gaps.map((g) => ({ from: Date.parse(g.from), to: Date.parse(g.to), words: `Not recorded ${formatTime(g.from)} to ${formatTime(g.to)}` })),
    ...(openGap ? [{ from: Date.parse(last!.at), to: Date.parse(end), words: `Not recorded since ${formatTime(last!.at)}` }] : []),
  ].filter((g) => g.to > s.from && g.from < s.to);
  const newest = shownGaps.at(-1);
  const gapX = newest ? xOf(Math.max(newest.from, s.from), s) : 0;
  // Early in the chart the gap's words run towards the aircraft's: they go above them.
  const gapWordsY = gapX < 25 && inFlight ? next.y - 10 : GROUND - 24;

  const span = (s.to - s.from) / MINUTE;
  const every = (minutes: number) => {
    const step = minutes * MINUTE;
    const out: number[] = [];
    for (let t = Math.ceil(s.from / step) * step; t <= s.to; t += step) out.push(t);
    return out;
  };
  const hourStep = Math.max(1, Math.ceil(span / 180)) * 30;

  const recorded = [
    figures?.offBlocksAt && `Off blocks ${formatTime(figures.offBlocksAt)}.`,
    figures?.takeOffAt && `Take-off ${formatTime(figures.takeOffAt)}.`,
    figures?.landedAt && `Landing ${formatTime(figures.landedAt)}.`,
    figures?.onBlocksAt && onStand && `On blocks ${formatTime(figures.onBlocksAt)}.`,
    ...shownGaps.map((g) => `${g.words}.`),
  ].filter(Boolean);

  const probed = probe && !parked ? probeAt(points, probe.time, gaps) : null;
  const probeX = probed ? xOf(probed.time, s) : 0;
  const flip = probeX > 62;

  /** Null before there is any layout to measure against. */
  const timeUnder = (e: MouseEvent<SVGSVGElement> | PointerEvent<SVGSVGElement>) => {
    const box = e.currentTarget.getBoundingClientRect();
    return box.width > 0 ? timeAt(((e.clientX - box.left) / box.width) * 100, s) : null;
  };
  const show = (time: number | null, pinned: boolean) => {
    if (last && time !== null) onProbe({ time, pinned });
  };
  const keys = (e: KeyboardEvent) => {
    if ((e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') || !last) return;
    e.preventDefault();
    const at = probeAt(points, probe ? probe.time + (e.key === 'ArrowRight' ? 5 : -5) * MINUTE : Date.parse(points[0].at), gaps);
    if (at) onProbe({ time: at.time, pinned: true });
  };
  /** The box is measured from the words; without layout it is left out. */
  const frame = (text: SVGTextElement | null) => {
    const box = text?.parentElement?.querySelector('rect');
    if (!text?.getBBox || !box) return;
    const words = text.getBBox();
    for (const [name, value] of Object.entries({ x: words.x - 8, y: words.y - 4, width: words.width + 16, height: words.height + 8 })) {
      box.setAttribute(name, String(value));
    }
  };

  const landed = !!figures?.landedAt;
  return (
    <section className={debrief ? 'wp-profile wp-profile--debrief' : 'wp-profile wp-app__line'} data-stage={stage ? stageSlug(stage) : undefined}
      data-state={debrief && !parked ? 'flight' : state} aria-label="Flight profile">
      <div className={start?.from ? 'wp-profile__cap wp-profile__cap--dep' : 'wp-profile__cap wp-profile__cap--dep wp-profile__cap--empty'}
        data-current={screen === 'prepare' ? '' : undefined}>
        <Skyline />
        {start?.from ? (
          <span className="wp-anchor">
            <button type="button" className="wp-profile__airport" aria-expanded={popups.open === 'cap-dep'} aria-controls="cap-dep"
              onClick={() => popups.toggle('cap-dep')}>
              <span className="wp-airport"><span className="wp-airport__code">{start.from}</span><AirportName code={start.from} /></span>
            </button>
            <span className="wp-popover" role="dialog" aria-label={start.from} id="cap-dep" hidden={popups.open !== 'cap-dep'}>
              <span className="wp-popover__title">{start.from}</span>
              <span className="wp-popover__body">As typed at Start. wayPoint has no airport data yet.</span>
            </span>
          </span>
        ) : <EmptyCap name="Departure" line={start ? 'from your booking' : 'not recorded'} />}
        {figures?.offBlocksAt
          ? <Block name="Off blocks" time={formatTime(figures.offBlocksAt)} line="recorded" />
          : drawing?.events.off
            ? <Block name="Off blocks" time={eventTime({ ...drawing.events.off, at: drawing.events.off.plan })} line={drawing.events.off.words} />
          : startedAt && screen === 'prepare' && <Block name="Prepare" time="" line={`since ${formatTime(start?.at ?? startedAt)}`} />}
      </div>
      <div className="wp-profile__chart">
        <p className="wp-visually-hidden" id="profile-summary">
          {drawing ? <>Plan {plan!.from} to {plan!.to}. <PlanSummaryText drawing={drawing} /></> : 'No plan. The line draws itself from the flight. '}
          {recorded.join(' ')}
        </p>
        <svg className="wp-profile__svg" role="img" aria-labelledby="profile-summary" tabIndex={0} width="100%" height="100%"
          onPointerMove={(e) => { if (e.pointerType === 'mouse' && !probe?.pinned) show(timeUnder(e), false); }}
          onPointerLeave={() => { if (!probe?.pinned) onProbe(null); }}
          onClick={(e) => show(timeUnder(e), true)}
          onKeyDown={keys}>
          {shownGaps.length > 0 && (
            <defs>
              <pattern id="profile-hatch" patternUnits="userSpaceOnUse" width="6" height="6" patternTransform="rotate(45)">
                <line className="wp-profile__hatch" x1="0" y1="0" x2="0" y2="6" />
              </pattern>
            </defs>
          )}
          {debrief && levelLines(fieldAltitude(points)).map((line) => [
            <line className="wp-profile__level" x1="0" x2="100%" y1={percent(line.y)} y2={percent(line.y)} key={`line ${line.name}`} />,
            <text className="wp-profile__level-name" x="0.4%" y={percent(line.y - 1.2)} key={line.name}>{line.name}</text>,
          ])}
          {STARS.map(([x, y]) => <circle className="wp-profile__star" cx={`${x}%`} cy={`${y}%`} r="0.8" key={x} />)}
          {every(10).map((t) => {
            const minute = new Date(t).getUTCMinutes();
            const length = minute === 0 ? 4.5 : minute === 30 ? 3.2 : 2;
            return <line className="wp-profile__tick" x1={percent(xOf(t, s))} x2={percent(xOf(t, s))} y1={`${GROUND}%`} y2={`${GROUND + length}%`} key={t} />;
          })}
          {!parked && every(hourStep).filter((t) => t >= s.from + 30 * MINUTE && t <= s.to - 10 * MINUTE).map((t) => (
            <text className="wp-profile__hour" x={percent(xOf(t, s))} y={`${GROUND - 2.6}%`} textAnchor="middle" key={t}>{formatTime(new Date(t).toISOString())}</text>
          ))}
          <svg className="wp-profile__lines" x="0" y="0" width="100%" height="100%" viewBox="0 0 1000 100" preserveAspectRatio="none">
            {drawing ? <path className="wp-profile__plan" d={drawing.path} />
              : !onStand && <path className="wp-profile__plan wp-profile__plan--none" d={`M${Math.round(acX * 1000) / 100} ${Math.round(acY * 100) / 100}H970`} />}
            {!parked && paths(s, points, gaps).map((part, i) => [
              <path className="wp-profile__flown-fill" d={part.fill} key={`fill ${i}`} />,
              <path className="wp-profile__flown" d={part.line} key={`line ${i}`} />,
            ])}
            {shownGaps.map((g) => {
              const [a, b] = [xOf(Math.max(g.from, s.from), s) * 10, xOf(Math.min(g.to, s.to), s) * 10];
              // The hatch reaches up to the line where the gap begins; it says nothing about a height.
              const y = yOf(drawnHeight(g.from));
              return <path className="wp-profile__gap" fill="url(#profile-hatch)" d={`M${a} ${y}H${b}V${GROUND}H${a}Z`} key={g.from} />;
            })}
          </svg>
          <line className="wp-profile__ground" x1="0" x2="100%" y1={`${GROUND}%`} y2={`${GROUND}%`} />
          {drawing && <PlanMarks drawing={drawing} flownHeight={drawnHeight} debrief={debrief} />}
          {newest && (
            <text className="wp-profile__mark" x={percent(gapX < 25 ? gapX + 0.6 : gapX - 0.6)} y={percent(gapWordsY)} textAnchor={gapX < 25 ? 'start' : 'end'}>
              {newest.words}
            </text>
          )}
          {mark && <text className="wp-profile__mark" x={percent(mark.x)} y={percent(mark.y)} textAnchor={mark.anchor}>
            {awaiting ? 'The profile draws here when wayPoint picks up the plan' : 'No plan: the line draws itself as you fly'}
          </text>}
          {flying && (
            <svg className="wp-profile__aircraft" data-state={stale ? 'stale' : undefined} x={percent(acX)} y={percent(acY)} width="1" height="1" overflow="visible">
              {shape ? <Shape shape={shape} stage={stage} grounded={grounded} /> : <g transform={grounded ? 'translate(0 -8.9)' : 'rotate(0)'}>
                {AIRCRAFT.map((d) => <path d={d} key={d} />)}
                {grounded && <><path className="wp-profile__gear" d="M-2.5 3V6.4M9.5 2.6V6.4" /><circle cx="-2.5" cy="7.2" r="1.5" /><circle cx="9.5" cy="7.2" r="1.3" /></>}
              </g>}
            </svg>
          )}
          {inFlight && drawing && nextFix && (
            <text className="wp-profile__next" x={percent(next.x)} dx={nextDx} y={percent(next.y)} textAnchor={next.anchor}>
              <tspan className="wp-profile__next-k">Next</tspan> <tspan className="wp-profile__next-v">{nextFix.ident}</tspan>
              {`, ${formatNumber(nextFix.distanceNm)} nm`}{nextFix.minutes === null ? '' : `, ${Math.max(1, Math.round(nextFix.minutes))} min`}
            </text>
          )}
          {inFlight && !drawing && last && (
            <text className="wp-profile__next" x={percent(next.x)} dx={nextDx} y={percent(next.y)} textAnchor={next.anchor}>
              <tspan className="wp-profile__next-v">{level(last.pressureAltitudeFt, last.altitudeFt, last.onGround)}</tspan>
              {figures?.takeOffAt && !last.onGround && `, ${formatNumber(Math.floor((Date.parse(last.at) - Date.parse(figures.takeOffAt)) / MINUTE))} min in the air`}
            </text>
          )}
          {state === 'silent' && (
            <text className="wp-profile__next" x={percent(next.x)} dx={nextDx} y={percent(next.y)} textAnchor={next.anchor}>
              <tspan className="wp-profile__next-k">Last seen</tspan> <tspan className="wp-profile__next-v">{formatTime(last!.at)}</tspan>
            </text>
          )}
          <g className="wp-profile__probe" {...({ hidden: !probed } as object)}>
            <line className="wp-profile__probe-line" x1={percent(probeX)} x2={percent(probeX)} y1="24%" y2={`${GROUND}%`} />
            <circle className="wp-profile__probe-dot" cx={percent(probeX)} cy={percent(probed?.heightFt != null ? yOf(probed.heightFt) : GROUND)} r="3"
              display={probed && probed.heightFt === null ? 'none' : undefined} />
            {probed && <rect className="wp-profile__probe-box" rx="6" />}
            <text className="wp-profile__probe-text" x={percent(flip ? probeX - 1.4 : probeX + 1.4)} y="62%" textAnchor={flip ? 'end' : 'start'} ref={frame}>
              {probed && `${formatTime(new Date(probed.time).toISOString())} · ${probed.gap ? 'Not recorded'
                : level(probed.pressureAltitudeFt, probed.altitudeFt, probed.onGround)}`}
            </text>
          </g>
        </svg>
      </div>
      <div className={arrival ? 'wp-profile__cap wp-profile__cap--arr' : 'wp-profile__cap wp-profile__cap--arr wp-profile__cap--empty'}
        data-current={onStand ? '' : undefined}>
        {arrival ? (
          <>
            <Skyline />
            <span className="wp-anchor">
              <button type="button" className="wp-profile__airport" aria-expanded={popups.open === 'cap-arr'} aria-controls="cap-arr"
                onClick={() => popups.toggle('cap-arr')}>
                <span className="wp-airport"><span className="wp-airport__code">{arrival}</span><AirportName code={arrival} /></span>
              </button>
              <span className="wp-popover" role="dialog" aria-label={arrival} id="cap-arr" data-align="end" hidden={popups.open !== 'cap-arr'}>
                <span className="wp-popover__title">{arrival}</span>
                <span className="wp-popover__body">{plan ? 'From the SimBrief plan.' : 'As typed at Start.'} wayPoint has no airport data yet.</span>
              </span>
            </span>
            {drawing?.events.on && (
              <Block name="On blocks" time={eventTime(drawing.events.on)} line={drawing.events.on.words} />
            )}
          </>
        ) : (
          <>
            <EmptyCap name="Arrival" line={landed ? 'not recorded' : 'shown after landing'} />
            {onStand && figures?.onBlocksAt && <Block name="On blocks" time={formatTime(figures.onBlocksAt)} line="recorded" />}
          </>
        )}
      </div>
      {onRecord && (
        <button type="button" className="wp-button wp-button--ghost wp-button--icon wp-button--sm wp-profile__record" aria-haspopup="dialog"
          aria-label="Flight record" onClick={(e) => onRecord(e.currentTarget)}>
          <Icon name="stages" />
        </button>
      )}
    </section>
  );
}
