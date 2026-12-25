// What a time away has on the page beside its sentence and its values: its buttons, the values to copy, the small steps under the aircraft and
// the rings around it. It draws what the stage model gives. A press goes out once, through the maps.
import { useContext, useEffect, useRef, useState, useSyncExternalStore, type ReactNode } from 'react';
import type { StageButton } from '../../stage/buttons.ts';
import type { StageDrawing } from '../../stage/model.ts';
import { Button } from '../../ui/base/Button.tsx';
import type { LineProps } from '../../ui/line/Line.tsx';
import { usePhone } from '../../ui/lib/phone.ts';
import { Menu, type MenuItem } from '../../ui/overlay/Menu.tsx';
import { Popover } from '../../ui/overlay/Popover.tsx';
import { ToastContext } from '../../useToast.ts';
import { may } from '../../wire/place.ts';
import type { SentId } from '../../wire/presses/index.ts';
import type { PageProps } from '../registry.ts';
import { awayWords, underAircraft } from './awaySteps.ts';

export const COPIES = { press: 'dis.values', label: 'Values to copy', icon: 'copy' } as const;

export interface AwayParts {
  /** On a phone a step that waits for the pilot takes the whole page: the weather is back with the answer. */
  fills: boolean;
  buttons: ReactNode[]; steps: LineProps['steps']; activity: LineProps['activity']; panels: ReactNode;
}

/** Null without a time away. */
export function useAway({ buttons, step }: StageDrawing, { lost, place, actions }: Pick<PageProps, 'lost' | 'place' | 'actions'>): AwayParts | null {
  const running = useSyncExternalStore(actions.subscribe, actions.running), phone = usePhone(), toast = useContext(ToastContext), opener = useRef<HTMLElement>(null);
  const [open, setOpen] = useState(false), [sure, setSure] = useState<StageButton | null>(null), copies = step?.copies ?? [];
  const send = actions.press as (id: SentId, args: unknown) => Promise<{ end: string }>;
  // One press of the pilot. Where another has to be done first, this one goes out only once the core has done that.
  const run = async (b: StageButton) => { if (!b.first || (await send(b.first, b.args)).end === 'done') await send(b.press as SentId, b.args); };
  // What it belongs to is gone: it closes, and does not open again by itself.
  const there = copies.length > 0, asked = !!sure && [buttons.filled, buttons.quiet, buttons.link].some((b) => b?.press === sure.press && b.label === sure.label && b.args.flight === sure.args.flight);
  useEffect(() => { if (!there) setOpen(false); }, [there]);
  useEffect(() => { if (sure && !asked) setSure(null); }, [asked]);
  if (!step) return null;
  const draw = (kind: 'filled' | 'quiet' | 'link') => {
    const b = buttons[kind];
    // On a phone the presses lie under the thumb: one that can't be taken back asks once more.
    return b && may(b.press as SentId, place) ? [<Button key={kind} kind={kind} icon={b.icon ?? undefined} press={b.press} disabled={b.disabled} busy={running.some((r) => r.id === b.press)}
      onPress={() => { if (!phone || !b.again) return void run(b); opener.current = document.querySelector(`[data-press="${b.press}"]`); setSure(b); }}>{b.label}</Button>] : [];
  };
  const copy = async (name: string, text: string) => {
    // A clipboard that refuses, as on a phone in the home network, says nothing: "Copied" would be untrue.
    try { await navigator.clipboard.writeText(text); } catch { return; }
    toast({ title: `${name} copied`, body: text });
  };
  const under = underAircraft(step, phone), values = copies.map((c): MenuItem => ({ icon: 'copy', text: c.name, note: c.shown, press: 'dis.copy', onPress: () => void copy(c.name, c.copied) }));
  return {
    fills: phone && !!under && !!(buttons.filled || buttons.quiet || there), buttons: [
      ...draw('filled'), ...draw('quiet'),
      ...(there ? [<Button key="copies" kind="quiet" icon={COPIES.icon} press={COPIES.press} opens={open} onPress={() => { opener.current = document.querySelector(`[data-press="${COPIES.press}"]`); setOpen(true); }}>{COPIES.label}</Button>] : []),
      ...draw('link'),
    ],
    steps: under && { ...under, words: awayWords }, activity: step.moves && { ...step.moves, work: step.work },
    panels: (
      <>
        <Popover anchor={opener} open={open && there} onClose={() => setOpen(false)} title={COPIES.label} close="Close" narrow list><Menu label={COPIES.label} items={values} onClose={() => setOpen(false)} /></Popover>
        <Popover anchor={opener} open={asked} onClose={() => setSure(null)} title={`${sure?.label ?? ''}?`} heading close="Close">
          {sure && <div className="wl-page-around__sure"><p>It can't be taken back.</p><Button kind="quiet" press="dis.again" onPress={() => setSure(null)}>Go back</Button><Button press={sure.press} disabled={lost} onPress={() => { setSure(null); void run(sure); }}>{sure.label}</Button></div>}
        </Popover>
      </>
    ),
  };
}
