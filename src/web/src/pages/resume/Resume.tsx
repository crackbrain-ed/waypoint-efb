// The page of a flight that was interrupted: what is known of it, and the two answers. Nothing is answered without a press.
import { useContext, useMemo, useState } from 'react';
import { interruptedOf, type InterruptedDrawing } from '../../stage/interrupted.ts';
import { nowOf } from '../../stage/model.ts';
import { useTools } from '../../tools.ts';
import { ToastContext } from '../../useToast.ts';
import { Icon } from '../../ui/base/Icon.tsx';
import { LeadValue } from '../../ui/base/LeadValue.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { Button } from '../../ui/base/Button.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { ValueGrid } from '../../ui/base/ValueGrid.tsx';
import { Line } from '../../ui/line/Line.tsx';
import { Dialog } from '../../ui/overlay/Dialog.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import type { Actions } from '../../wire/actions.ts';
import { useAircraftDrawing } from '../aircraftDrawing.ts';
import { Counting } from '../around/Counting.tsx';
import { Head } from '../Frame.tsx';
import type { PageProps, Told } from '../registry.ts';
import { Press, useMore, useSaid, valueProps } from '../stageParts.tsx';

/** What is kept and what is not is said before the press. The press is a quiet button, and no Enter meant for the page reaches it. */
function End({ end, told, lost, actions, onClose }: { end: InterruptedDrawing['end']; told: Told; lost: boolean; actions: Actions; onClose: () => void }) {
  const [busy, setBusy] = useState(false), [refused, setRefused] = useState<string | null>(null);
  const send = async () => {
    setBusy(true);
    setRefused(null);
    const went = await actions.press('int.end', end.args);
    setBusy(false);
    if (went.end === 'refused') setRefused([went.says, went.fix].filter(Boolean).join(' '));
    else if (went.end === 'done') onClose();
  };
  return (
    <Dialog title={end.title} onClose={busy ? undefined : onClose} actions={[
      { text: end.go, press: 'int.end', danger: true, busy, disabled: lost, onPress: () => void send() }, { text: end.keep, press: 'int.keep', main: true, disabled: busy, onPress: onClose },
    ]}>
      <Counting told={told} lost={lost} actions={actions} />
      <p>{end.text}</p>
      <ul className="wl-page-around__limits">
        {end.limits.map((l) => <li className="wl-page-around__limit" key={l.text} data-v="int.board"><Icon name={l.icon} size={18} /><span>{l.head && <><b className="wl-page-around__name">{l.head}</b> </>}{l.text}</span></li>)}
      </ul>
      {refused && <div className="wl-page-around__refused"><Sentence tone="failed" icon="failed">{refused}</Sentence></div>}
    </Dialog>
  );
}

function Board({ drawing, told, lost, place, actions, still, nav }: PageProps & { drawing: InterruptedDrawing }) {
  // An answer that came too late for its question is said also when another question stands here by then.
  const { values, buttons: { filled, quiet }, picture, position, end } = drawing, now = nowOf(told), said = useSaid({ ...drawing, buttons: { ...drawing.buttons, link: { press: 'int.end', label: '', icon: null, args: {}, disabled: false } } }, lost, actions), plane = useAircraftDrawing(picture.model.aircraft.type);
  const more = useMore({ list: drawing.list, values, stops: {}, planSource: null }), show = useContext(ToastContext), [ending, setEnding] = useState(false), [lead, ...others] = values;
  /** A refused clipboard says nothing: "Copied" would be untrue. */
  const copy = async () => {
    try {
      await navigator.clipboard.writeText(position!);
      show({ title: 'Copied', body: position! });
    } catch { /* A device on the home network and the tablet have no clipboard. The position stands on the page. */ }
  };
  const drawn = (v: typeof lead) => ({ ...valueProps(v, now, lost, !said.refused), more: more.of(v) });
  return (
    <div className="wl-root">
      <AppShell title={drawing.list.title} place={place} nav={nav} header={<Head told={told} lost={lost} />}
        stage={{
          sentence: <div data-v="int.board">{said.drawn}</div>,
          values: lead && <ValueGrid lead={<LeadValue {...drawn(lead)} word={lead.wire === 'int.position'} />}>{others.map((v) => <Value key={v.wire} {...drawn(v)} />)}</ValueGrid>,
          actions: <>
            {filled && (filled.press === 'int.copy' ? <Button press="int.copy" icon="copy" onPress={() => void copy()}>{filled.label}</Button> : <Press kind="filled" button={filled} actions={actions} />)}
            {quiet && <Button kind="quiet" press="int.ask" disabled={quiet.disabled} onPress={() => setEnding(true)}>{quiet.label}</Button>}
          </>,
          line: plane !== undefined && <Line model={{ ...picture.model, nodes: picture.model.nodes.map((n) => ({ ...n, press: undefined })) }} label={picture.label} list={picture.list} drawing={plane} still={still} activity={null} />,
        }} />
      {more.drawn}
      {ending && <End end={end} told={told} lost={lost} actions={actions} onClose={() => setEnding(false)} />}
    </div>
  );
}

export default function Resume(props: PageProps) {
  const { told, lost, last, instead } = props, names = useTools();
  const drawing = useMemo(() => interruptedOf(told, { lost, last: last.current }), [told, lost, last, names]);
  return drawing ? <Board key={drawing.key} {...props} drawing={drawing} /> : instead;
}
