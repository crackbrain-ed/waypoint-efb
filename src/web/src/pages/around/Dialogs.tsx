// What lies over every page: a message, the question before the flight is dropped or ended, the report, and in the tablet the question
// before anything opens on the PC. wayPoint files no report by itself and cancels nothing in another system.
import { type ContextType, useContext, useEffect, useId, useLayoutEffect, useRef, useState, type ReactNode, type RefObject } from 'react';
import { askWith } from '../../onThePc.ts';
import { reportLink, reportText, reportWords, type ReportFact, type ReportKind } from '../../report.ts';
import { questionOf, sameFlight, stillAsked, type Ending } from '../../stage/dialogs.ts';
import { useTools } from '../../tools.ts';
import type { ReportDraft } from '../../useReport.ts';
import { ToastContext } from '../../useToast.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Icon } from '../../ui/base/Icon.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { WorkingRing } from '../../ui/base/WorkingRing.tsx';
import { TextField } from '../../ui/form/TextField.tsx';
import { Dialog } from '../../ui/overlay/Dialog.tsx';
import { Toast } from '../../ui/overlay/Toast.tsx';
import type { Actions } from '../../wire/actions.ts';
import { useOutside } from '../outside.tsx';
import { Counting } from './Counting.tsx';
import type { AroundProps, Over } from '../registry.ts';

type Refusal = Parameters<ContextType<typeof ToastContext>>[0];

/**
 * What goes and what stays is said before the press. The press itself is a quiet button, and no Enter meant for the page reaches it. It goes
 * with its question, but not while a press is on its way or was refused: "It has left its stand" comes when it can't be asked any more.
 */
function End({ told, lost, actions, ending, onClose, onEnd, onRefused }: Pick<AroundProps, 'told' | 'lost' | 'actions'> & { ending: Ending; onClose: () => void; onEnd: () => void; onRefused: (says: Refusal | null) => void }) {
  const [busy, setBusy] = useState(false), [refused, setRefused] = useState<string | null>(null), [never, setNever] = useState(false);
  const { title, text, limits, keep, go } = questionOf(told, ending), id = ending.kind === 'cancel' ? 'more.cancel' : 'more.end';
  const asked = stillAsked(told, ending), over = !asked && !busy && refused === null, here = useRef(false), show = useContext(ToastContext);
  useEffect(() => { here.current = true; return () => { here.current = false; }; }, []);
  useEffect(() => { if (over) onClose(); }, [over]);
  // Refused for good: that press would only be refused again. A flight that can't be cancelled any more can still be ended.
  const dead = refused !== null && !busy && (never || !asked), ends = dead && ending.kind === 'cancel' && stillAsked(told, { ...ending, kind: 'end' });
  // The button that had the focus is gone.
  useEffect(() => { if (dead) document.querySelector<HTMLElement>('.wl-dialog__title')?.focus(); }, [dead]);
  const send = async () => {
    setBusy(true);
    setRefused(null);
    onRefused(null);
    const went = await actions.press(id, { flight: ending.flight });
    if (!here.current) {
      // Its flight is gone, and the dialog with it: the words are still told.
      if (went.end === 'refused') show({ title: went.says, body: went.fix ?? '', icon: 'needs-you' });
      return;
    }
    setBusy(false);
    if (went.end === 'done') onClose();
    else if (went.end === 'refused') {
      setNever(went.code === 'not-cancellable');
      setRefused([went.says, went.fix].filter(Boolean).join(' '));
      onRefused({ title: went.says, body: went.fix ?? '', icon: 'needs-you' });
    }
  };
  if (over) return null;
  return (
    <Dialog title={title} onClose={busy ? undefined : onClose} actions={[
      ...(!dead ? [{ text: go, press: id, danger: true, busy, disabled: lost || !asked, onPress: () => void send() }] : ends ? [{ text: questionOf(told, { ...ending, kind: 'end' }).go, press: 'more.end', disabled: lost, onPress: onEnd }] : []),
      { text: keep, press: 'more.keep', main: true, disabled: busy, onPress: onClose },
    ]}>
      <Counting told={told} lost={lost} actions={actions} />
      <p>{text}</p>
      <ul className="wl-page-around__limits">
        {limits.map((l) => <li className="wl-page-around__limit" key={l.icon} data-v={l.wire}><Icon name={l.icon} size={18} /><span>{l.head && <><b className="wl-page-around__name">{l.head}</b> </>}{l.text}</span></li>)}
      </ul>
      {refused && <div className="wl-page-around__refused"><Sentence tone="failed" icon="needs-you">{refused}</Sentence></div>}
    </Dialog>
  );
}

const TOO_LONG = 'Too long for the link. The press copies the details; paste them into Details on GitHub.';
const BY_HAND = 'Too long for the link. Copy this and paste it into Details on GitHub.';
const ACCOUNT = 'You need a GitHub account. Issues are public: anyone can read them.';

/** A fact that was taken out stays out when the report opens again; a line of the log is known by its words, as its number moves on. */
const keyOf = (fact: ReportFact) => (fact.name === 'Log' ? fact.text : fact.id);
const without = (facts: ReportFact[], removed: string[]) => facts.flatMap((f) => (removed.includes(keyOf(f)) ? [] : [f]));

/** A text of several lines. Nothing is sent from it. */
function Long({ label, hint, rows, most, value, onType }: { label: string; hint?: string; rows: number; most: number; value: string; onType: (value: string) => void }) {
  const id = useId();
  return (
    <div className="wl-text-field">
      <label className="wl-text-field__label" htmlFor={id}>{label}</label>
      <textarea className="wl-text-field__input wl-page-around__long" id={id} rows={rows} maxLength={most} value={value} placeholder={hint} data-press="report.text" onChange={(e) => onType(e.target.value)} />
    </div>
  );
}

/** What wayPoint adds, each with its own Remove. */
function Facts({ facts, removed, setRemoved }: { facts: ReportFact[] | 'reading' | 'unread'; removed: string[]; setRemoved: (next: string[]) => void }) {
  const box = useRef<HTMLElement>(null), id = useId();
  // The row whose button was pressed and is gone: the focus goes to the one in its place, or to Put back.
  const gone = useRef<number | null>(null);
  useLayoutEffect(() => {
    if (gone.current === null) return;
    const buttons = box.current!.querySelectorAll('button');
    buttons[Math.min(gone.current, buttons.length - 1)]?.focus();
    gone.current = null;
  }, [removed]);
  const change = (next: string[], at: number) => { gone.current = at; setRemoved(next); };
  const known = typeof facts === 'string' ? [] : facts, kept = without(known, removed);
  return (
    <section className="wl-page-around__facts" aria-labelledby={id} ref={box}>
      <h3 className="wl-page-around__name" id={id}>Added for you</h3>
      {facts === 'reading' ? <p className="wl-page-around__reading" role="status"><WorkingRing icon="hourglass" work />Reading the details</p>
        : facts === 'unread' ? <p role="status">wayPoint can't read its details now. You can still report.</p>
          : <p>Sent word for word. Remove what you don't want.</p>}
      {kept.length > 0 && (
        <ul>
          {kept.map((fact, i) => {
            const words = fact.name;
            return (
            <li className="wl-page-around__added" data-long={fact.text.length > 100 || undefined} key={fact.id}>
              <span className="wl-page-around__fact" data-v="report.fact"><b className="wl-page-around__name">{words}</b> {fact.text}</span>
              <Button kind="link" press="report.remove" onPress={() => change([...removed, keyOf(fact)], i)}><span aria-hidden="true">Remove</span><span className="wl-said">Remove {words}</span></Button>
            </li>
            );
          })}
        </ul>
      )}
      {kept.length < known.length && <Button kind="link" press="report.remove" onPress={() => change([], 0)}>Put back</Button>}
    </section>
  );
}

/** Asks for what wayPoint adds. A second one while the first still runs is dropped, so it waits for that and asks then. */
function useFacts(actions: Actions, kind: ReportKind, last: boolean, opening: RefObject<boolean>) {
  const [facts, setFacts] = useState<ReportFact[] | 'reading' | 'unread'>('reading');
  useEffect(() => {
    let here = true, off = () => {};
    const read = async () => {
      const went = await actions.press('report.open', { kind, last });
      if (!here) return;
      if (went.end === 'dropped') {
        off = actions.subscribe(() => { if (!actions.running().some((r) => r.id === 'report.open')) { off(); void read(); } });
      } else if (went.end !== 'done') setFacts('unread');
      else if (!opening.current) setFacts(went.answer);
    };
    void read();
    return () => { here = false; off(); };
  }, [actions, kind, last]);
  return facts;
}

/**
 * Report a problem, or suggest an improvement: what the pilot writes, what wayPoint adds, and the link that opens GitHub filled in. The pilot
 * presses Submit there. Escape and a press beside it close it like Close, also once GitHub is open: what was typed is kept until Done.
 */
function Report({ kind, last, draft, told, lost, actions, onKeep, onClose }: NonNullable<Over['report']> & Pick<AroundProps, 'told' | 'lost' | 'actions'> & { onKeep: (draft: ReportDraft) => void; onClose: (done: boolean) => void }) {
  const [typed, setTyped] = useState(draft), [pressed, setPressed] = useState(false), [copied, setCopied] = useState(false), [refused, setRefused] = useState(false);
  // Counts the presses on Copy that the clipboard refused: each selects the text in the box.
  const [asked, setAsked] = useState(0);
  const opening = useRef(false), box = useRef<HTMLTextAreaElement>(null), boxId = useId(), showToast = useContext(ToastContext);
  // After the press they would be sent without having been shown.
  const facts = useFacts(actions, kind, last, opening);
  const set = (next: Partial<ReportDraft>) => {
    const now = { ...typed, ...next };
    setTyped(now);
    onKeep(now);
  };
  const kept = typeof facts === 'string' ? [] : without(facts, typed.removed);
  const { href, copies } = reportLink(kind, typed, kept), text = reportText(kind, typed, kept), ready = !!typed.title.trim() && !!typed.what.trim();
  // A phone on the home network has no clipboard.
  const byHand = refused || !navigator.clipboard;
  useEffect(() => { if (pressed) document.querySelector<HTMLElement>('.wl-dialog .wl-button:not(.wl-button--quiet):not(.wl-button--link)')?.focus(); }, [pressed]);
  useEffect(() => {
    if (asked === 0) return;
    box.current?.focus();
    box.current?.select();
  }, [asked]);

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(text);
      setRefused(false);
      return true;
    } catch {
      setRefused(true);
      return false;
    }
  };
  const pressCopy = async () => { if (await copy()) showToast({ title: 'Copied', body: '' }); else setAsked((n) => n + 1); };
  const opened = () => {
    opening.current = true;
    setPressed(true);
    if (copies) void copy().then(setCopied);
  };
  return (
    <Dialog title={reportWords[kind].heading} onClose={() => onClose(false)} actions={[
      // Once GitHub is open Done is the one way out: two that close it can't be told apart.
      ...(pressed ? [] : [{ text: 'Close', press: 'report.close', onPress: () => onClose(false) }]),
      { text: pressed ? 'Open again' : 'Open on GitHub', press: 'report.site', icon: 'external', href, main: !pressed, disabled: !ready, onPress: opened },
      ...(pressed ? [{ text: 'Done', press: 'report.close', main: true, onPress: () => onClose(true) }] : []),
    ]}>
      <div className="wl-page-around__report">
        <Counting told={told} lost={lost} actions={actions} />
        {pressed ? (
          <div role="status">
            <p>GitHub opened in your browser. Press Submit there.{copied && ' The details are copied. Paste them into Details.'}</p>
            <p>Nothing there? Copy the details and paste them.</p>
          </div>
        ) : (
          <>
            <TextField label="Title" hint="In a few words" most={100} value={typed.title} press="report.text" onType={(title) => set({ title })} />
            <Long label={reportWords[kind].what} rows={5} most={1000} value={typed.what} onType={(what) => set({ what })} />
            {kind === 'problem' && <Long label="What you did before" hint="Optional" rows={3} most={600} value={typed.did} onType={(did) => set({ did })} />}
            <Facts facts={facts} removed={typed.removed} setRemoved={(removed) => set({ removed })} />
            <p>{ACCOUNT}</p>
            <p>A screenshot helps. Drag it into GitHub's page yourself, and check it shows nothing private.</p>
          </>
        )}
        {copies && (byHand || !pressed) && <p role="status">{byHand ? BY_HAND : TOO_LONG}</p>}
        <div><Button kind="link" icon="copy" press="report.copy" onPress={() => void pressCopy()}>Copy the details</Button></div>
        {(refused || (copies && byHand)) && (
          <div className="wl-text-field">
            <label className="wl-text-field__label" htmlFor={boxId}>Select all of it and copy.</label>
            <textarea className="wl-text-field__input wl-page-around__long" id={boxId} readOnly rows={6} value={text} ref={box} />
          </div>
        )}
      </div>
    </Dialog>
  );
}

/** The same from the tablet: the empty form, in the PC's browser. Nothing is typed here, as no text can go along with the press. */
function ReportOnThePc({ kind, actions, onClose }: { kind: ReportKind; actions: Actions; onClose: () => void }) {
  const outside = useOutside(actions);
  return (
    <Dialog title={reportWords[kind].heading} onClose={onClose} actions={[
      { text: 'Close', press: 'report.close', onPress: onClose }, { text: 'Open on GitHub', press: 'report.site', icon: 'external', main: true, onPress: () => void outside('report.site', { kind }) },
    ]}>
      <div className="wl-page-around__report">
        <p>You write it on GitHub, in your PC's browser. The form opens empty.</p>
        <p>To have wayPoint fill in its details, open Settings, wayPoint on the PC.</p>
        <p>{ACCOUNT}</p>
      </div>
    </Dialog>
  );
}

/** The first step before anything opens on the PC. When it goes away unanswered, as the page locks, nothing opens. */
function OnThePc() {
  const [asked, setAsked] = useState(false), waiting = useRef<((yes: boolean) => void) | null>(null);
  const say = (yes: boolean) => {
    waiting.current?.(yes);
    waiting.current = null;
    setAsked(false);
  };
  useLayoutEffect(() => {
    const gone = askWith(() => new Promise<boolean>((ok) => {
      // One question at a time: the newest press is the one that is asked about.
      waiting.current?.(false);
      waiting.current = ok;
      setAsked(true);
    }));
    return () => {
      gone();
      waiting.current?.(false);
      waiting.current = null;
    };
  }, []);
  return asked && (
    <Dialog title="Open on the PC?" onClose={() => say(false)} actions={[
      { text: 'Not now', press: 'pc.notNow', onPress: () => say(false) }, { text: 'Open on the PC', press: 'pc.open', main: true, onPress: () => say(true) },
    ]}>This opens on your PC's screen. It can cover the sim.</Dialog>
  );
}

export default function Dialogs({ told, lost, actions, over }: AroundProps) {
  useTools();
  const { message, report, ending, onEnding } = over, asks = ending && sameFlight(told, ending) ? ending : null, gone = ending !== null && !asks;
  // The question does not come back with the next flight.
  // A refusal that stood in it is told as a message, or its words would go with the flight.
  const refused = useRef<Refusal | null>(null), show = useContext(ToastContext);
  useEffect(() => {
    if (!gone) return;
    if (refused.current) show(refused.current);
    refused.current = null;
    onEnding(null);
  }, [gone]);
  let open: ReactNode = null;
  if (report) open = __TABLET__ ? <ReportOnThePc key={report.kind} kind={report.kind} actions={actions} onClose={() => over.onReportClose(false)} />
    : <Report key={`${report.kind} ${report.last}`} {...report} told={told} lost={lost} actions={actions} onKeep={over.onReportKeep} onClose={over.onReportClose} />;
  return (
    <>
      {asks && <End key={asks.kind} told={told} lost={lost} actions={actions} ending={asks} onRefused={(says) => { refused.current = says; }}
        onEnd={() => { refused.current = null; onEnding({ ...asks, kind: 'end' }); }} onClose={() => { refused.current = null; onEnding(null); }} />}
      {open}
      {__TABLET__ && <OnThePc />}
      <Toast text={message?.title ?? null} icon={message?.icon} second={message?.body || undefined} lasting={message?.lasting} close="Dismiss" onDismiss={over.onMessageGone} />
    </>
  );
}
