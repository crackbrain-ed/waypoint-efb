import { useRef, useState } from 'react';
import { Button } from '../../base/Button.tsx';
import { LeadValue } from '../../base/LeadValue.tsx';
import { Sentence, type SentenceProps } from '../../base/Sentence.tsx';
import { Value, type ValueProps } from '../../base/Value.tsx';
import { ValueGrid } from '../../base/ValueGrid.tsx';
import type { LinePicture } from '../../line/geometry.ts';
import { Line } from '../../line/Line.tsx';
import { Dialog } from '../../overlay/Dialog.tsx';
import { Popover } from '../../overlay/Popover.tsx';
import { AppShell } from '../../shell/AppShell.tsx';
import { Header } from '../../shell/Header.tsx';
import { NavRail } from '../../shell/NavRail.tsx';
import page from '../../../../../../design-system/line/scenes/resume.json';
import { clockInHead, moreInBar, moreInHead } from '../more.tsx';
import { AIRLINER } from '../plane.ts';
import { inWindow, Opens } from '../Opens.tsx';
import { draw, places, type Shown } from '../tree.tsx';

/** A flight that was interrupted: what was saved, and its two answers. The data are the page's own, kept by pages/around/standingScenes.test.ts. */
interface View {
  title: string; header: { callsign: string | null; from: string | null; to: string | null; free: string; meta: string; clock: string; old: boolean };
  sentence: Omit<SentenceProps, 'children'> & { words: string }; values: (ValueProps & { word?: boolean })[];
  buttons: { kind: 'filled' | 'quiet'; icon?: string; label: string; press: string; disabled: boolean }[];
  line: LinePicture; label: string; list: string[]; opens?: string; panel?: Shown;
}
const all = page as unknown as Record<string, View>;
export const views = Object.keys(all);
export const sizes: [number, number][] = [[360, 780], [700, 450]];
export const kept: [number, number][] = [[390, 844], [800, 1280], [1280, 800]];
const none = () => {};

export default function Scene({ view = 'interrupted' }: { view?: string }) {
  const { title, header: { from, to, free, callsign, ...header }, sentence, values: [lead, ...values], buttons, line, label, list, opens, panel } = all[view], [open, setOpen] = useState(false), opener = useRef<HTMLElement>(null);
  const show = (at: HTMLElement) => { opener.current = at; setOpen(true); };
  return (
    <Opens now={!!opens} press={panel?.kind === 'dialog' ? '.wl-header__clock' : `[data-press="${opens}"]`}><div className="wl-root">
      <AppShell title={title} place="pc" nav={<NavRail places={places} value="fly" onPick={none} press="nav.place" label="Places" mark="wayPoint" more={moreInBar} />}
        header={<Header {...header} callsign={callsign ?? undefined} route={from && to ? <><b>{from}</b> to <b>{to}</b></> : free} clockMore={{ ...clockInHead, onPress: show }} more={moreInHead} />}
        stage={{
          sentence: <Sentence {...sentence}>{sentence.words}</Sentence>,
          values: lead && <ValueGrid lead={<LeadValue {...lead} more={lead.more && { ...lead.more, open: open && opens === 'more.value', onPress: show }} />}>{values.map((v) => <Value key={v.wire} {...v} />)}</ValueGrid>,
          // Behind a dialog nothing can be pressed: its own filled button is the one of the page then.
          actions: panel?.kind !== 'dialog' && buttons.map(({ label: text, ...b }) => <Button key={b.press} {...b} onPress={() => setOpen(true)}>{text}</Button>),
          line: <Line model={line} label={label} list={list} drawing={AIRLINER} still activity={null} />,
        }} />
      {panel?.kind === 'panel' && <Popover anchor={opener} open={open} onClose={() => setOpen(false)} title={panel.title} heading close="Close">{panel.inside.map(draw)}</Popover>}
      {panel?.kind === 'dialog' && open && <Dialog title={panel.title} actions={panel.answers!.map(({ leads: _, ...a }) => ({ ...a, onPress: none }))}>{panel.inside.map(draw)}</Dialog>}
    </div></Opens>
  );
}

/** Resume is in the window without scrolling, and the other answer too but in the lowest window, where the page scrolls to it. Also nothing of the stage lies on another part. */
export function check(view = 'interrupted'): string[] {
  const wrong: string[] = [], { panel } = all[view];
  for (const b of document.querySelectorAll('.wl-app-shell .wl-button[data-press^="int."]')) { if (innerHeight < 500 && b.matches('.wl-button--quiet')) continue; const at = b.getBoundingClientRect(); if (at.bottom > innerHeight + 0.5 || at.right > innerWidth) wrong.push(`"${b.textContent}" is not in the window`); }
  if (panel) wrong.push(...inWindow(panel.kind === 'dialog' ? '.wl-dialog' : innerWidth <= 700 ? '.wl-bottom-sheet' : '.wl-popover'));
  const parts = ['.wl-app-shell__values', '.wl-app-shell__said'].flatMap((s) => [...document.querySelectorAll(s)]).map((e) => e.getBoundingClientRect()).filter((r) => r.height);
  parts.forEach((a, i) => parts.slice(i + 1).forEach((b) => { if (a.top < b.bottom - 1 && b.top < a.bottom - 1 && a.left < b.right - 1 && b.left < a.right - 1) wrong.push('the values and the sentence lie on each other'); }));
  return wrong;
}
