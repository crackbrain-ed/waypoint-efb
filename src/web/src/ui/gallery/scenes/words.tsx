import type { ReactNode } from 'react';
import guide from '../../../../../../design-system/line/wording.md?raw';
import { Button } from '../../base/Button.tsx';
import { Icon } from '../../base/Icon.tsx';
import { Sentence, type SentenceProps } from '../../base/Sentence.tsx';
import { StepNote } from '../../base/StepNote.tsx';
import { Value } from '../../base/Value.tsx';
import { WindowsNote } from '../../data/WindowsNote.tsx';
import { Row } from '../../form/Row.tsx';
import { Switch } from '../../form/Switch.tsx';
import { Dialog } from '../../overlay/Dialog.tsx';
import { Toast } from '../../overlay/Toast.tsx';
import { kindsOf } from '../kinds.ts';
import { State } from '../State.tsx';
import './words.css';

const KINDS = kindsOf(guide), on = { press: 'example', onPress: () => {} };
/** One text as the page draws it: its first sentence, and the rest behind it. */
const said = (text: string, look: Omit<SentenceProps, 'children' | 'second'>) => { const [first, ...rest] = text.split(/(?<=\.) /); return <Sentence {...look} second={rest.join(' ') || undefined} key={text}>{first}</Sentence>; };
const each = (look: Omit<SentenceProps, 'children' | 'second'>) => (good: string[]) => good.map((text) => said(text, look));
/** Title and body, one after the other. */
const pairs = (good: string[]) => good.flatMap((title, i) => (i % 2 ? [] : [{ title, body: good[i + 1] }]));

/** Each kind on the component that says it in the app. */
const DRAWN: Record<string, (good: string[]) => ReactNode> = {
  button: (good) => <div className="g-row">{good.map((text, i) => <Button kind={i ? 'quiet' : 'filled'} key={text} {...on}>{text}</Button>)}</div>,
  pressed: each({ tone: 'working', icon: 'hourglass' }),
  waiting: each({ tone: 'working', icon: 'hourglass' }),
  success: each({ icon: 'check' }),
  question: (good) => good.map((text, i) => (text === 'Yes' || text === 'No' ? <Button kind="quiet" {...on} key={text}>{text}</Button> : text.endsWith('?') ? <StepNote tone="turn" icon="hand" tag="Your turn" filled={good[i + 1] && !/\?$|^(Yes|No)$/.test(good[i + 1]) ? { label: good[i + 1], ...on } : null} key={text}>{text}</StepNote> : null)),
  confirm: ([title, text, act, keep]) => <Dialog title={title} actions={[{ text: act, press: 'act', danger: true, onPress: on.onPress }, { text: keep, press: 'keep', main: true, onPress: on.onPress }]}>{text}</Dialog>,
  caution: each({ tone: 'caution', icon: 'needs-you' }),
  warning: ([title, act]) => <><Sentence tone="caution" icon="gauge" second={act}>{title}</Sentence><WindowsNote app="wayPoint" title={title} body={act} when="10:24" buttons={[]} label={title} /></>,
  fault: each({ tone: 'failed', icon: 'failed' }),
  unsure: each({ tone: 'caution', icon: 'needs-you' }),
  novalue: (good) => good.map((text) => { const [label, sign] = text.split(', '); return <Value wire="x.value" label={label} state="sign" sign={sign} key={text} />; }),
  empty: each({}),
  setting: ([help]) => <ul style={{ width: '100%', maxWidth: 704 }}><Row label="File the plan" note={help}><Switch on {...on} /></Row></ul>,
  notification: (good) => <>{pairs(good).map((one) => <WindowsNote app="wayPoint" {...one} when="10:24" buttons={[]} label={one.title} key={one.title} />)}<Toast text={good[0]} icon="bell" second={good[1]} lasting close="Dismiss" seconds={1e6} onDismiss={on.onPress} /></>,
  label: (good) => good.map((text) => <Value wire="x.value" label={text} figure="10:24" unit="Z" key={text} />),
  // What is heard stands beside what is seen.
  spoken: (good) => good.map((text) => { const [word, object] = text.split(': '); return <div className="g-row" key={text}>{object ? <Button kind="quiet" name={text} {...on}>{word}</Button> : <Icon name="gauge" label={text} />}<q className="g-quiet">{text}</q></div>; }),
};

export const views = KINDS.map(({ id }) => id);
export const sizes: [number, number][] = [[1920, 1080]];
export const kept: [number, number][] = [[1920, 1080], [390, 844]];
/** The ring of a working sentence has its still picture in Sentence. */
export const stillElsewhere = true;

export default function Scene({ view = views[0] }: { view?: string }) {
  const { id, name, pattern, good } = KINDS.find((kind) => kind.id === view)!;
  return <div className="g-states g-states--one"><State name={name}><p className="g-quiet">{pattern.split('`').map((part, i) => (i % 2 ? <code key={i}>{part}</code> : part))}</p>{DRAWN[id](good)}</State></div>;
}

/** No text is cut off. */
export const check = (): string[] => [...document.querySelectorAll<HTMLElement>('.g-state *, .wl-dialog *, .wl-toast *')]
  .filter((e) => e.scrollWidth > e.clientWidth + 1 && getComputedStyle(e).overflowX !== 'visible' && !e.matches('.wl-said')).map((e) => `"${e.textContent}" is cut`);
