// The debrief of one flight on the line. `own`: the flight that has just ended, with its report, the end of its connection and the ways on.
// Everything it presses goes through the maps. The report goes only by the tracker's own buttons, which the core presses.
import { useContext, useEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react';
import type { OpenDebrief } from '../../debriefPage.ts';
import type { StageButton } from '../../stage/buttons.ts';
import { approachWords } from '../../approachWords.ts';
import { endOf } from '../../flightEnd.ts';
import { READ_AGAIN } from '../../phrases.ts';
import { belowOf, headings, muted, readAt } from '../../stage/debrief/below.ts';
import { debriefTop, type DebriefTop } from '../../stage/debrief/debrief.ts';
import { freeAt, slotsOf, type Slot } from '../../stage/debrief/held.ts';
import { measured } from '../../stage/insights/measured.ts';
import { seenTimes } from '../../stage/debrief/path.ts';
import { legTo } from '../../stage/leg.ts';
import { offlineAt } from '../../stage/offline.ts';
import { momentOf, nowOf } from '../../stage/model.ts';
import type { Debrief as Recorded, MuteTopic } from '../../state.ts';
import { useTools } from '../../tools.ts';
import { Button } from '../../ui/base/Button.tsx';
import { LeadValue } from '../../ui/base/LeadValue.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { hasPresses, StepNote, type StepPress } from '../../ui/base/StepNote.tsx';
import { Value, type ValueProps } from '../../ui/base/Value.tsx';
import { ValueGrid } from '../../ui/base/ValueGrid.tsx';
import { endOfLine } from '../../ui/line/geometry.ts';
import { Line } from '../../ui/line/Line.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { DebriefRows } from '../../ui/lib/debrief.tsx';
import { usePhone } from '../../ui/lib/phone.ts';
import { ToastContext } from '../../useToast.ts';
import type { Actions } from '../../wire/actions.ts';
import { activities as maps } from '../../wire/activities.ts';
import { may } from '../../wire/place.ts';
import type { SentId } from '../../wire/presses/index.ts';
import { useEndFix } from './useEndFix.tsx';
import { useAircraftDrawing } from '../aircraftDrawing.ts';
import { Head, HeadLines } from '../Frame.tsx';
import { useAround } from '../fly/airports.tsx';
import { stepWords } from '../fly/steps.ts';
import { inOrder } from '../../stage/stepNote.ts';
import { useNames } from '../logbook/useNames.ts';
import type { PageProps } from '../registry.ts';
import { drawSentence, sentenceProps, useMore, useNet, useOuts, valueProps } from '../stageParts.tsx';

export const BACK = 'Back';
/** Every press of this page whose refusal is said in the place of its sentence. */
const PRESSED: readonly SentId[] = ['deb.done', 'deb.flyOn', 'deb.reportSend', 'deb.leave', 'dis.stop', 'dis.done', 'dis.skip', 'fly.openTracker', 'fly.reportSent', 'fly.withoutReport', 'end.sendIt', 'end.noReport', 'end.later', 'end.stay', 'end.disconnect', 'deb.mute', 'deb.compare'];
/** Done was refused because the report is open: the page asks, and that is the answer. */
const REPORT_OPEN = 'report-open';
const AGAIN = 5000;

/** The recording, read once and again after a press that changes it. What is on the page stays when it can't be read again. */
function useRecorded(flight: string, load: OpenDebrief['load'], stands: string) {
  const [read, setRead] = useState<{ debrief: Recorded | null; error: string | null }>({ debrief: null, error: null }), [turn, setTurn] = useState(0), again = () => setTurn((n) => n + 1);
  useEffect(() => {
    let left = false;
    load(flight).then((debrief) => { if (!left) setRead({ debrief, error: null }); }, (e: Error) => { if (!left) setRead((now) => ({ debrief: now.debrief, error: e.message })); });
    return () => { left = true; };
  }, [flight, turn, stands]);
  const waits = read.error !== null && read.debrief === null;
  useEffect(() => { if (!waits) return; const timer = setTimeout(again, AGAIN); return () => clearTimeout(timer); }, [waits, turn]);
  return { ...read, again };
}

/** How long it took against the plan is never cut. */
export const wholly = (p: ValueProps): ValueProps => (p.under ? { ...p, under: { ...p.under, whole: true } } : p);

export interface DebriefProps extends PageProps { from: OpenDebrief; flight: string; own: boolean }
export function Debrief({ from, flight, own, ...page }: DebriefProps) {
  const { told, lost } = page, { debrief, error, again } = useRecorded(flight, from.load, own ? `${endOf(told)}` : ''), [asked, setAsked] = useState(false), [sent, setSent] = useState(false);
  // The names in its sentences come with the catalogue, after the first picture.
  const names = useTools(), top = useMemo(() => debriefTop(told, debrief, own, { lost, asked, sent, unread: error, maps }, debrief ? offlineAt(debrief.aways ?? [], seenTimes(debrief)) : []), [told, debrief, own, lost, asked, sent, error, names]);
  // From a list there is nothing to show before it is read.
  if (!top) return <Unread {...page} error={error} from={from} again={again} />;
  return <Drawn {...page} from={from} flight={flight} own={own} debrief={debrief} top={top} again={again} onAsk={() => { setSent(false); setAsked(true); }} onSent={() => setSent(true)} />;
}

/** Without the core the line over the head says why it can't be read. */
function Unread({ told, lost, place, nav, error, from, again }: PageProps & { error: string | null; from: OpenDebrief; again: () => void }) {
  return (
    <div className="wl-root">
      <AppShell title="Debrief" place={place} nav={nav} header={<Head told={told} lost={lost} />}>
        <Sentence tone={error ? 'failed' : 'working'} icon={error ? 'failed' : null} work={!error && !lost} second={lost ? undefined : error ?? undefined}>{error ? "The debrief was not read." : 'Reading the flight.'}</Sentence>
        {error && <Button kind="quiet" icon="refresh" press="deb.again" disabled={lost} onPress={again}>{READ_AGAIN}</Button>}
        <Button kind="link" icon="chevron-left" press="deb.back" onPress={from.close}>{BACK}</Button>
      </AppShell>
    </div>
  );
}

function useRefused(actions: Actions) {
  return useSyncExternalStore(actions.subscribe, () => PRESSED.map((id) => ({ id, refusal: actions.refusal(id) })).find(({ id, refusal }) => refusal && !(id === 'deb.done' && refusal.code === REPORT_OPEN))?.refusal ?? null);
}

/** The rows around a countdown, and for a moment after it: the page then draws them in the places they had. */
function useSlots(rows: DebriefTop['rows']): Slot[] | null {
  const was = useRef<Slot[] | null>(null), [, again] = useState(0), at = Date.now(), slots = was.current = slotsOf(was.current, rows.questions, at), free = freeAt(slots, at);
  useEffect(() => { if (free === null) return; const timer = setTimeout(() => again((n) => n + 1), Math.max(0, free - Date.now())); return () => clearTimeout(timer); }, [free]);
  return slots;
}

function Drawn({ told, lost, place, actions, still, nav, from, flight, own, debrief, top, again, onAsk, onSent }: PageProps & Omit<DebriefProps, keyof PageProps> & {
  debrief: Recorded | null; top: DebriefTop; again: () => void; onAsk: () => void; onSent: () => void;
}) {
  const slots = useSlots(top.rows), { values, picture, ways, asking } = top, { sentence, questions, buttons } = slots ? { ...top.rows, sentence: top.ending && top.sentence } : top, now = nowOf(top.told), show = useContext(ToastContext), refused = useRefused(actions), running = useSyncExternalStore(actions.subscribe, actions.running);
  const send = actions.press as (id: SentId, args: unknown) => ReturnType<Actions['press']>, busy = (id: string) => running.some((r) => r.id === id);
  // A second press of a button would be refused after one that worked.
  const at = useRef(false), said = useRef<HTMLDivElement>(null), asks = useRef(false);
  const press = async ({ press: id, args }: StageButton) => {
    if (id === 'deb.again') return again();
    if (id === 'deb.done' && top.unsent && !(args as { without?: boolean }).without) { asks.current = true; return onAsk(); }
    if (at.current && id !== 'deb.leave' && id !== 'dis.stop') return;
    at.current = true;
    try {
      const went = await send(id as SentId, args);
      if (went.end === 'refused' && went.code === REPORT_OPEN) { asks.current = true; onAsk(); }
      if (went.end !== 'done') return;
      if (id === 'deb.done') from.close();
      if (id === 'deb.flyOn') from.flyOn();
      if (id === 'deb.reportSend') onSent();
    } finally { at.current = false; }
  };
  // The question that a press has opened takes the focus.
  useEffect(() => { if (asking && asks.current) { asks.current = false; said.current?.focus(); } }, [asking]);
  const button = (b: StageButton, kind: 'filled' | 'quiet' | 'link') => <Button kind={kind} icon={b.icon ?? undefined} press={b.press} disabled={b.disabled} busy={busy(b.press)} onPress={() => void press(b)} key={`${kind} ${b.press}`}>{b.label}</Button>;

  // The pilot's own word on an ask that is open stands in the list of the report, or of the large value.
  const holder = values.find((v) => v.wire === 'deb.report') ?? values[0], words = top.open.flatMap((o) => o.presses);
  const listed = useMemo(() => ({ list: top.list, stops: top.stops, planSource: top.planSource, values: values.map((v) => ({ ...v, lead: v === holder ? true as const : undefined })) }), [top]);
  // On a phone the presses lie under the thumb: one that can't be taken back asks once more.
  const phone = usePhone(), [sure, setSure] = useState<string | null>(null), asksOnce = words.find((b) => b.press === sure);
  const more = useMore(listed, words.length > 0 && (asksOnce ? <div className="wl-page-around__sure"><p>It can't be taken back.</p><Button kind="quiet" press="dis.again" onPress={() => setSure(null)}>Go back</Button>{button(asksOnce, 'quiet')}</div>
    : <>{words.map((b) => (phone && b.again ? <Button kind="quiet" icon={b.icon ?? undefined} press={b.press} disabled={b.disabled} onPress={() => setSure(b.press)} key={b.press}>{b.label}</Button> : button(b, 'quiet')))}</>));
  const drawing = { ...top, atc: null, calls: false, clear: null, activity: null, stage: 'onStand' as const };
  const online = useNet(drawing, place, actions), around = useAround({ told: top.told, lost, still, actions }, drawing), plane = useAircraftDrawing(picture.model.aircraft.type), { nodes, hangs } = endOfLine(picture.model.nodes, phone), moment = own ? momentOf(top.told, 'onStand', picture.model) : null;
  const props = values.map((v) => ({ lead: v.lead, ...wholly(valueProps(v, now, lost)), more: more.of(v) })), lead = props.find((p) => p.lead);
  const pressed = (['filled', 'quiet', 'link'] as const).flatMap((kind) => { const b = buttons[kind]; return b && may(b.press as SentId, place) ? [button(b, kind)] : []; });
  const mute = async (topic: MuteTopic, forGood: boolean) => { const went = await actions.press('deb.mute', { topic, forGood }); if (went.end === 'done') { const { title, body } = muted(topic, forGood); show({ icon: 'mute', title, body }); again(); } };
  const compare = async () => { const went = await actions.press('deb.compare', { flight }); if (went.end === 'done') again(); };
  const fix = useEndFix(flight, debrief?.end ?? null, { actions, lost, again, above: top.above });
  // A name that is not known yet comes once the core has answered.
  const nameOf = useNames(), dep = debrief?.start?.from ?? null, arr = debrief?.start?.to ?? null;
  const { figures } = top, slewAbove = !!top.questions?.some((q) => q.key === 'slew'), below = useMemo(() => debrief && belowOf(debrief, figures, slewAbove), [debrief, figures, slewAbove]);
  const pressOf = (b: StageButton): StepPress => ({ press: b.press, label: b.label, icon: b.icon, disabled: b.disabled, busy: busy(b.press), onPress: () => void press(b) });
  const stand = (slots ?? questions?.map((q): Slot => ({ key: q.key, q, gone: null })))?.map(({ key, q, gone }) => {
    const words = q && <div data-v="deb.say" ref={q.key === 'question' ? said : undefined} tabIndex={-1}>{drawSentence(q.sentence, lost)}</div>, mine = (gone?.q ?? q)?.presses.filter((b) => may(b.press as SentId, place)) ?? [];
    // Two long presses stand under each other on a phone, as on Fly.
    if (phone && q?.key === 'parked' && !gone) return { key, name: q.sentence.text, sentence: <div data-v="deb.say" tabIndex={-1}><StepNote {...sentenceProps(q.sentence, lost)} {...Object.fromEntries(mine.filter((b) => b.kind !== 'link').map((b) => [b.kind, pressOf(b)]))} outs={{ on: mine.filter((b) => b.kind === 'link').map(pressOf) }} /></div> };
    return { key, name: q?.sentence.text ?? '', sentence: gone ? <div className="wl-page-around__held"><div className="wl-page-around__held-was" aria-hidden="true">{drawSentence(gone.q.sentence, true)}</div><div className="wl-page-around__held-now">{words}</div></div> : words,
      presses: mine.map((b) => (gone ? <Button kind={b.kind} icon={b.icon ?? undefined} press={b.press} onPress={() => {}} gone key={b.press}>{b.label}</Button> : button(b, b.kind))) };
  });
  const its = (all: StageButton[]) => all.filter((b) => may(b.press as SentId, place)).map(pressOf), order = top.ending && inOrder(top.ending.ways), [filled, quiet] = [buttons.filled, buttons.quiet].map((b) => (b ? its([b])[0] : null));
  // On a phone the rows would stand between the words and their presses.
  const whole = phone && !!stand?.length;
  const note = order && { filled, quiet, answers: its(top.ending!.answers), outs: { on: its(order.on), without: its(order.without), stop: its(order.stop) } }, asks_ = note && sentence && <StepNote {...sentenceProps(sentence, lost)} {...note} part={whole ? undefined : 'words'} />;
  // The question stays with its presses under what was refused.
  const drawn = refused && !lost ? <><Sentence tone="failed" icon="failed" second={refused.fix ?? undefined}>{refused.says}</Sentence>{asks_}</>
    : asks_ ?? (sentence && drawSentence(sentence, lost));
  // Without the core its own sentence says all that the line over the head would. Until it is drawn the line stands.
  const lines = useContext(HeadLines);
  return (
    <div className="wl-root" data-act={top.act ?? undefined}>
      <AppShell title={top.list.title} place={place} nav={nav} sky={around.sky}
        header={<HeadLines.Provider value={lost ? null : lines}><Head told={{ ...top.told, now: told.now }} lost={lost} net={online.state} outs={useOuts(ways.outs, place, actions)} /></HeadLines.Provider>}
        stage={{
          // The rows below have the finding of their own: the sentence is the one of the page.
          sentence: drawn && <div data-v="deb.say" ref={said} tabIndex={-1}>{drawn}</div>,
          asks: stand,
          values: <ValueGrid lead={lead && <LeadValue {...lead} />}>{props.filter((p) => !p.lead).map(({ lead: _, ...p }) => <Value key={p.wire} {...p} />)}</ValueGrid>,
          actions: note ? !whole && hasPresses(note, phone) && <StepNote {...note} part="presses" /> : own ? pressed.length > 0 && (phone && pressed.length === 2 && questions?.some((q) => q.key === 'unread') ? <div className="wl-app-shell__pair">{pressed}</div> : pressed) : <Button kind="quiet" icon="chevron-left" press="deb.back" onPress={from.close}>{BACK}</Button>,
          moment,
          line: plane !== undefined && <Line model={{ ...picture.model, nodes: nodes.map((n) => ({ ...n, press: more.stop(n.id) })) }} label={picture.label} list={[...picture.list, ...around.said]} drawing={plane} still={still} moment={moment ?? { flight, stage: 'kept' }} look={legTo(nodes, more.at)}
            steps={top.steps && { under: hangs, words: stepWords, ...top.steps }} activity={top.moves}>{around.under}</Line>,
          below: debrief && below && <DebriefRows below={below} approach={debrief} approachWords={approachWords} ends={{ from: dep, to: arr }} names={{ from: dep && nameOf(dep), to: arr && nameOf(arr) }} words={headings} measured={measured}
            read={(at) => readAt(debrief, below.path.chart, at)} busy={busy} lost={lost} onMute={(topic, forGood) => void mute(topic as MuteTopic, forGood)} onCompare={() => void compare()} end={fix.end} />,
        }} />
      {more.drawn}{around.drawn}{fix.ask}
      {online.menu}
    </div>
  );
}
