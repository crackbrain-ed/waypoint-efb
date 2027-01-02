// The debrief of one flight on the line. `own`: the flight that has just ended, with its report, the end of its connection and the ways on.
// Everything it presses goes through the maps. The report goes only by the tracker's own buttons, which the core presses.
import { useContext, useEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react';
import type { OpenDebrief } from '../../debriefPage.ts';
import type { StageButton } from '../../stage/buttons.ts';
import type { StageSentence } from '../../stage/sentence.ts';
import { approachWords } from '../../approachWords.ts';
import { endOf } from '../../flightEnd.ts';
import { CHECK_AGAIN } from '../../phrases.ts';
import { reportStands, stepsLeft } from '../../stage/debrief/report.ts';
import { belowOf, headings, muted, readAt } from '../../stage/debrief/below.ts';
import { debriefTop, noteOfAll, type DebriefTop } from '../../stage/debrief/debrief.ts';
import { counting, freeAt, slotsOf, type Slot } from '../../stage/debrief/held.ts';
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
import { StepNote, type StepPress } from '../../ui/base/StepNote.tsx';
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
import { useLineDrawing } from '../aircraftDrawing.ts';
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
  const { told, lost } = page, { debrief, error, again } = useRecorded(flight, from.load, own ? `${endOf(told)}` : ''), [sentAt, setSentAt] = useState<string | null>(null), sent = sentAt !== null && sentAt === reportStands(told);
  // The names in its sentences come with the catalogue, after the first picture.
  const names = useTools(), top = useMemo(() => debriefTop(told, debrief, own, { lost, sent, unread: error, maps }, debrief ? offlineAt(debrief.aways ?? [], seenTimes(debrief)) : []), [told, debrief, own, lost, sent, error, names]);
  // From a list there is nothing to show before it is read.
  if (!top) return <Unread {...page} error={error} from={from} again={again} />;
  return <Drawn {...page} from={from} flight={flight} own={own} debrief={debrief} top={top} again={again} onSent={() => setSentAt(reportStands(told))} />;
}

/** Without the core the line over the head says why it can't be read. */
function Unread({ told, lost, place, nav, error, from, again }: PageProps & { error: string | null; from: OpenDebrief; again: () => void }) {
  return (
    <div className="wl-root">
      <AppShell title="Debrief" place={place} nav={nav} header={<Head told={told} lost={lost} />}>
        <Sentence tone={error ? 'failed' : 'working'} icon={error ? 'failed' : null} work={!error && !lost} second={lost ? undefined : error ?? undefined}>{error ? "The debrief was not read." : 'Reading the flight.'}</Sentence>
        {error && <Button kind="quiet" icon="refresh" press="deb.again" disabled={lost} onPress={again}>{CHECK_AGAIN}</Button>}
        <Button kind="link" icon="chevron-left" press="deb.back" onPress={from.close}>{BACK}</Button>
      </AppShell>
    </div>
  );
}

function useRefused(actions: Actions) {
  return useSyncExternalStore(actions.subscribe, () => PRESSED.map((id) => ({ refusal: actions.refusal(id) })).find(({ refusal }) => refusal)?.refusal ?? null);
}

/** The rows around a countdown, and for a moment after it: the page then draws them in the places they had. */
function useSlots(rows: DebriefTop['rows']): Slot[] | null {
  const was = useRef<Slot[] | null>(null), [, again] = useState(0), at = Date.now(), slots = was.current = slotsOf(was.current, rows, at), free = freeAt(slots, at);
  useEffect(() => { if (free === null) return; const timer = setTimeout(() => again((n) => n + 1), Math.max(0, free - Date.now())); return () => clearTimeout(timer); }, [free]);
  return slots;
}

function Drawn({ told, lost, place, actions, still, nav, from, flight, own, debrief, top, again, onSent }: PageProps & Omit<DebriefProps, keyof PageProps> & {
  debrief: Recorded | null; top: DebriefTop; again: () => void; onSent: () => void;
}) {
  const slots = useSlots(top.rows), { values, picture, ways, buttons } = top, { sentence, questions, note } = slots ? { questions: top.rows, sentence: top.ending && top.sentence, note: top.ending } : top, now = nowOf(top.told), show = useContext(ToastContext), refused = useRefused(actions), running = useSyncExternalStore(actions.subscribe, actions.running);
  const send = actions.press as (id: SentId, args: unknown) => ReturnType<Actions['press']>, busy = (id: string) => running.some((r) => r.id === id);
  // A second press of a button would be refused after one that worked.
  const at = useRef(false);
  const press = async ({ press: id, args }: StageButton) => {
    if (id === 'deb.again') return again();
    if (at.current && id !== 'deb.leave' && id !== 'dis.stop') return;
    at.current = true;
    try {
      const went = await send(id as SentId, args);
      if (went.end !== 'done') return;
      if (id === 'deb.done') from.close();
      if (id === 'deb.flyOn') from.flyOn();
      if (id === 'deb.reportSend') onSent();
    } finally { at.current = false; }
  };
  const button = (b: StageButton, kind: 'filled' | 'quiet' | 'link') => <Button kind={kind} icon={b.icon ?? undefined} press={b.press} disabled={b.disabled} busy={busy(b.press)} onPress={() => void press(b)} key={`${kind} ${b.press}`}>{b.label}</Button>;

  // The pilot's own word on an ask that is open stands in the list of the report, or of the large value.
  const holder = values.find((v) => v.wire === 'deb.report') ?? values[0], words = top.open.flatMap((o) => o.presses);
  const listed = useMemo(() => ({ list: top.list, stops: top.stops, planSource: top.planSource, values: values.map((v) => ({ ...v, lead: v === holder ? true as const : undefined })) }), [top]);
  // On a phone the presses lie under the thumb: one that can't be taken back asks once more.
  const phone = usePhone(), [sure, setSure] = useState<string | null>(null), asksOnce = words.find((b) => b.press === sure);
  const more = useMore(listed, words.length > 0 && (asksOnce ? <div className="wl-page-around__sure"><p>It can't be taken back.</p><Button kind="quiet" press="dis.again" onPress={() => setSure(null)}>Go back</Button>{button(asksOnce, 'quiet')}</div>
    : <>{words.map((b) => (phone && b.again ? <Button kind="quiet" icon={b.icon ?? undefined} press={b.press} disabled={b.disabled} onPress={() => setSure(b.press)} key={b.press}>{b.label}</Button> : button(b, 'quiet')))}</>));
  const drawing = { ...top, atc: null, calls: false, clear: null, activity: null, stage: 'onStand' as const };
  const online = useNet(drawing, place, actions), around = useAround({ told: top.told, lost, still, actions }, drawing), plane = useLineDrawing(picture.model.aircraft.type), { nodes, hangs } = endOfLine(picture.model.nodes, phone), moment = own ? momentOf(top.told, 'onStand', picture.model) : null;
  const props = values.map((v) => ({ lead: v.lead, ...wholly(valueProps(v, now, lost)), more: more.of(v) })), lead = props.find((p) => p.lead);
  const pressed = (['filled', 'quiet', 'link'] as const).flatMap((kind) => { const b = buttons[kind]; return b && may(b.press as SentId, place) ? [button(b, kind)] : []; });
  const mute = async (topic: MuteTopic, forGood: boolean) => { const went = await actions.press('deb.mute', { topic, forGood }); if (went.end === 'done') { const { title, body } = muted(topic, forGood); show({ icon: 'mute', title, body }); again(); } };
  const compare = async () => { const went = await actions.press('deb.compare', { flight }); if (went.end === 'done') again(); };
  const fix = useEndFix(flight, debrief?.end ?? null, { actions, lost, again, above: top.above });
  // A name that is not known yet comes once the core has answered.
  const nameOf = useNames(), dep = debrief?.start?.from ?? null, arr = debrief?.start?.to ?? null;
  const { figures } = top, left = stepsLeft(top.steps), slewAbove = !!top.questions?.some((q) => q.key === 'slew'), below = useMemo(() => debrief && belowOf(debrief, figures, slewAbove), [debrief, figures, slewAbove]);
  const its = (all: readonly StageButton[]) => all.filter((b) => may(b.press as SentId, place)).map(pressOf);
  /** The sentence with its presses under it. */
  const noteOf = (said: StageSentence, { filled, answers, ways }: NonNullable<DebriefTop['note']>) => { const { on, without, stop } = inOrder(ways); return <StepNote below {...sentenceProps(said, lost)} filled={filled && its([filled])[0]} answers={its(answers)} outs={{ on: its(on), without: its(without), stop: its(stop) }} />; };
  const pressOf = (b: StageButton): StepPress => ({ press: b.press, label: b.label, icon: b.icon, disabled: b.disabled, busy: busy(b.press), onPress: () => void press(b) });
  const stand = (slots ?? questions?.map((q): Slot => ({ key: q.key, q, gone: null })))?.map(({ key, q, gone }) => {
    const words = q && <div data-v="deb.say" tabIndex={-1}>{gone || counting(q) ? drawSentence(q.sentence, lost) : noteOf(q.sentence, noteOfAll(q.presses))}</div>, mine = (gone ? gone.q.presses : q && counting(q) ? q.presses : []).filter((b) => may(b.press as SentId, place));
    return { key, name: q?.sentence.text ?? '', sentence: gone ? <div className="wl-page-around__held"><div className="wl-page-around__held-was" aria-hidden="true">{drawSentence(gone.q.sentence, true)}</div><div className="wl-page-around__held-now">{words}</div></div> : words,
      presses: mine.map((b) => (gone ? <Button kind={b.kind} icon={b.icon ?? undefined} press={b.press} onPress={() => {}} gone key={b.press}>{b.label}</Button> : button(b, b.kind))) };
  });
  const asks = note && sentence && noteOf(sentence, note);
  // The question stays with its presses under what was refused.
  const drawn = refused && !lost ? <><Sentence tone="failed" icon="failed" second={refused.fix ?? undefined}>{refused.says}</Sentence>{asks}</>
    : asks ?? (sentence && drawSentence(sentence, lost));
  // Without the core its own sentence says all that the line over the head would. Until it is drawn the line stands.
  const lines = useContext(HeadLines);
  return (
    <div className="wl-root" data-act={top.act ?? undefined}>
      <AppShell title={top.list.title} place={place} nav={nav} sky={around.sky}
        header={<HeadLines.Provider value={lost ? null : lines}><Head told={{ ...top.told, now: told.now }} lost={lost} net={online.state} outs={useOuts(ways.outs, place, actions)} /></HeadLines.Provider>}
        stage={{
          // The rows below have the finding of their own: the sentence is the one of the page.
          sentence: drawn && <div data-v="deb.say" tabIndex={-1}>{drawn}</div>,
          asks: stand,
          values: <ValueGrid lead={lead && <LeadValue {...lead} />}>{props.filter((p) => !p.lead).map(({ lead: _, ...p }) => <Value key={p.wire} {...p} />)}</ValueGrid>,
          actions: own ? pressed.length > 0 && pressed : <Button kind="quiet" icon="chevron-left" press="deb.back" onPress={from.close}>{BACK}</Button>,
          moment,
          line: plane !== undefined && <Line model={{ ...picture.model, nodes: nodes.map((n) => ({ ...n, press: more.stop(n.id) })) }} label={picture.label} list={[...picture.list, ...around.said]} drawing={plane} still={still} moment={moment ?? { flight, stage: 'kept' }} look={legTo(nodes, more.at)}
            steps={left && { under: hangs, words: stepWords, ...left }} activity={top.moves}>{around.under}</Line>,
          below: debrief && below && <DebriefRows below={below} approach={debrief} approachWords={approachWords} ends={{ from: dep, to: arr }} names={{ from: dep && nameOf(dep), to: arr && nameOf(arr) }} words={headings} measured={measured}
            read={(at) => readAt(debrief, below.path.chart, at)} busy={busy} lost={lost} onMute={(topic, forGood) => void mute(topic as MuteTopic, forGood)} onCompare={() => void compare()} end={fix.end} />,
        }} />
      {more.drawn}{around.drawn}{fix.ask}
      {online.menu}
    </div>
  );
}
