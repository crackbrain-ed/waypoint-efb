// The presses of the step in front, its small steps under its stop, and what moves on the line. It draws what the stage model gives: a press
// goes out once, through the maps, and none is offered while another of the flight is on its way.
import { useContext, useEffect, useRef, useState, useSyncExternalStore, type ReactNode } from 'react';
import { PlacesContext } from '../../components/NavRail.tsx';
import type { AskPress } from '../../stage/asks.ts';
import type { StageButton } from '../../stage/buttons.ts';
import type { StageDrawing } from '../../stage/model.ts';
import type { StageList } from '../../stage/more.ts';
import type { SmallStep } from '../../stage/step.ts';
import { Button } from '../../ui/base/Button.tsx';
import { MoreList } from '../../ui/base/MoreList.tsx';
import type { LineProps } from '../../ui/line/Line.tsx';
import { usePhone } from '../../ui/lib/phone.ts';
import { Menu, type MenuItem } from '../../ui/overlay/Menu.tsx';
import { Popover } from '../../ui/overlay/Popover.tsx';
import { ReportContext } from '../../useReport.ts';
import { ToastContext } from '../../useToast.ts';
import { may } from '../../wire/place.ts';
import type { PressId, SentId } from '../../wire/presses/index.ts';
import { OutLink, useOutside } from '../outside.tsx';
import type { PageProps } from '../registry.ts';
import { panels, panelsOf, stepWords, underStop, type Panel } from './steps.ts';

type Kind = 'filled' | 'quiet' | 'link';
type Open = Panel | 'steps';

export interface Asks {
  buttons: ReactNode[];
  press: (kind: Kind, button: StageButton) => ReactNode;
  steps: LineProps['steps'];
  activity: LineProps['activity'];
  /** On a phone a question with ATC over it takes the whole page: the weather is back with the answer. */
  fills: boolean;
  /** Under the list of a stop. */
  underList: (list: StageList) => ReactNode;
  panels: ReactNode;
}

export function useDispatch({ buttons, step, atc, ways: { outs } }: StageDrawing, { told, lost, place, actions, front }: Pick<PageProps, 'told' | 'lost' | 'place' | 'actions' | 'front'>): Asks {
  const running = useSyncExternalStore(actions.subscribe, actions.running), phone = usePhone(), go = useContext(PlacesContext), { open: report } = useContext(ReportContext), toast = useContext(ToastContext), outside = useOutside(actions);
  const [open, setOpen] = useState<Open | null>(null), [sure, setSure] = useState<AskPress | null>(null), opener = useRef<HTMLElement>(null), close = () => setOpen(null);
  const run = (b: AskPress) => {
    switch (b.press) {
      case 'more.bring': return front.bring(b.args.ask as string);
      case 'dis.later': return front.putAway(b.args.flight as string);
      case 'plg.toPlugins': return go('settings', { plugin: b.args.plugin as string });
      case 'report.open': return report('problem');
      default: return void (actions.press as (id: SentId, args: unknown) => Promise<unknown>)(b.press as SentId, b.args);
    }
  };
  // On a phone the presses lie under the thumb: one that can't be taken back asks once more.
  const pressed = (b: AskPress) => { if (phone && b.again) setSure(b); else run(b); };
  const busy = (b: AskPress) => running.some((r) => r.id === b.press);
  const off = (b: AskPress) => b.disabled || (!busy(b) && running.length > 0 && (actions.waits as (id: PressId, args: unknown) => boolean)(b.press as PressId, b.args));
  const press: Asks['press'] = (kind, b) => <Button key={kind} kind={kind} icon={b.icon ?? undefined} press={b.press} disabled={off(b)} busy={busy(b)} onPress={() => pressed(b)}>{b.label}</Button>;
  const here = (b: StageButton | null): b is StageButton => !!b && may(b.press as PressId, place);

  const all: AskPress[] = [...(step?.ways ?? []).filter(here), ...(step?.wrong ? [{ press: 'report.open', label: 'Report a problem', icon: 'external', args: {}, disabled: lost }] : [])], copies = step?.copies ?? [];
  const opens = (panel: Panel, { press: id, label, icon } = panels[panel]) => (
    <Button key={panel} kind="quiet" icon={icon} press={id} opens={open === panel} onPress={() => { opener.current = document.querySelector(`[data-press="${id}"]`); setOpen(open === panel ? null : panel); }}>{label}</Button>
  );
  const stand = panelsOf(step && { ...step, ways: all });
  const drawn = [
    ...(['filled', 'quiet'] as const).flatMap((kind) => (here(buttons[kind]) ? [press(kind, buttons[kind])] : [])), ...(stand.length > 1 ? [<div className="wl-app-shell__pair" key="pair">{stand.map((p) => opens(p))}</div>] : stand.map((p) => opens(p))),
    ...(here(buttons.link) ? [press('link', buttons.link)] : []),
  ];
  const copy = async (name: string, text: string) => {
    // A clipboard that refuses, as on a phone in the home network, says nothing: "Copied" would be untrue.
    try { await navigator.clipboard.writeText(text); } catch { return; }
    toast({ title: `${name} copied`, body: text });
  };

  const rows = (steps: readonly SmallStep[]) => steps.map(({ press: b, ...s }) => ({ ...s, ...(b && here(b) && { press: { id: b.press, label: b.label, icon: b.icon ?? undefined, disabled: off(b), busy: busy(b), run: () => pressed(b) } }) }));
  const under = underStop(step, phone), many = (step?.steps.length ?? 0) > 1;
  const steps: LineProps['steps'] = under ? {
    ...under, words: stepWords, steps: rows(under.steps),
    ...(many && { onAll: () => { opener.current = document.querySelector('[data-press="steps.all"]'); setOpen('steps'); } }),
  } : null;

  // What a panel belongs to is gone: it closes, and does not open again by itself.
  const there = open === 'ways' ? all.length > 0 : open === 'values' ? copies.length > 0 : open === 'steps' ? many : true;
  useEffect(() => { if (!there) close(); }, [there]);
  const still = !!sure && [...all, buttons.filled, buttons.quiet, buttons.link].some((b) => b?.press === sure.press && b.label === sure.label && b.args.ask === sure.args.ask);
  useEffect(() => { if (sure && !still) setSure(null); }, [still]);
  const menu = all.map((b): MenuItem => ({ icon: b.icon ?? 'check', text: b.label, press: b.press, disabled: off(b) || busy(b), onPress: () => pressed(b) }));
  const values = copies.map((c): MenuItem => ({ icon: 'copy', text: c.name, note: c.shown, press: 'dis.copy', onPress: () => void copy(c.name, c.copied) }));
  const charts = outs.find((w) => w.press === 'out.charts');
  return {
    fills: phone && !!step && !!atc && !!buttons.filled, buttons: drawn, press, steps, activity: step?.moves ? { ...step.moves, work: step.work } : null,
    underList: ({ presses = [], charts: led }) => {
      const its = presses.filter(here);
      return its.length > 0 || (led && charts) ? (
        <>
          {its.map((b) => <Button key={b.press} kind="link" icon={b.icon ?? undefined} press={b.press} disabled={off(b)} busy={busy(b)} onPress={() => pressed(b)}>{b.label}</Button>)}
          {led && charts?.href && <OutLink className="wl-button wl-button--link" href={charts.href} press="out.charts" onOpen={() => void outside('out.charts', { flight: charts.args.flight as string })}>{charts.text}</OutLink>}
        </>
      ) : undefined;
    },
    panels: (
      <>
        <Popover anchor={opener} open={open === 'ways' && all.length > 0} onClose={close} title={panels.ways.label} close="Close" narrow list><Menu label={panels.ways.label} items={menu} onClose={close} /></Popover>
        <Popover anchor={opener} open={open === 'values' && copies.length > 0} onClose={close} title={panels.values.label} close="Close" narrow list><Menu label={panels.values.label} items={values} onClose={close} /></Popover>
        <Popover anchor={opener} open={open === 'steps' && many} onClose={close} title={stepWords.all} heading close="Close">{step && <MoreList rows={step.steps.map((s) => ({ label: s.name, text: stepWords.states[s.state] }))} names />}</Popover>
        <Popover anchor={opener} open={still} onClose={() => setSure(null)} title={`${sure?.label ?? ''}?`} heading close="Close">
          {sure && <div className="wl-page-around__sure"><p>It can't be taken back.</p><Button kind="quiet" press="dis.again" onPress={() => setSure(null)}>Go back</Button><Button press={sure.press} disabled={off(sure)} onPress={() => { setSure(null); run(sure); }}>{sure.label}</Button></div>}
        </Popover>
      </>
    ),
  };
}
