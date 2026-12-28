// The presses of the step in front, its small steps under its stop, and what moves on the line. It draws what the stage model gives: a press
// goes out once, through the maps, and none is offered while another of the flight is on its way.
import { useContext, useEffect, useRef, useState, useSyncExternalStore, type ReactNode } from 'react';
import { PlacesContext } from '../../places.ts';
import type { AskPress } from '../../stage/asks.ts';
import type { StageButton } from '../../stage/buttons.ts';
import type { StageQuestion } from '../../stage/dispatch.ts';
import type { StageDrawing } from '../../stage/model.ts';
import type { StageList } from '../../stage/more.ts';
import type { SmallStep } from '../../stage/step.ts';
import { Button } from '../../ui/base/Button.tsx';
import { MoreList } from '../../ui/base/MoreList.tsx';
import type { LineProps } from '../../ui/line/Line.tsx';
import { useLowPhone, usePhone } from '../../ui/lib/phone.ts';
import { Menu, type MenuItem } from '../../ui/overlay/Menu.tsx';
import { Popover } from '../../ui/overlay/Popover.tsx';
import { ReportContext } from '../../useReport.ts';
import { ToastContext } from '../../useToast.ts';
import { may } from '../../wire/place.ts';
import type { PressId } from '../../wire/presses/index.ts';
import type { Stage as Bands } from '../../ui/shell/AppShell.tsx';
import { OfpLink, OutLink, useOutside } from '../outside.tsx';
import type { PageProps } from '../registry.ts';
import { drawSentence, useEarly } from '../stageParts.tsx';
import { useChain } from './chain.ts';
import { useAsked } from './useAsked.ts';
import { panels, panelsOf, underStop, wordsOf, type Panel } from './steps.ts';

type Kind = 'filled' | 'quiet' | 'link';
/** What is open, and for which question. */
interface Open { panel: Panel | 'steps'; of: string }
/** A question with its presses: the only one, or one of several that stand at once. */
type Asked = Omit<StageQuestion, 'sentence'> & { text: string; link: StageButton | null };
const ONE = 'one';
/** On a phone the pilot's own word that it is done, booked or not, and the plan that is offered share the row of the filled button: a row more would make the page scroll, and the rows stand closer. */
const besideFilled = (q: Asked, phone: boolean): boolean => phone && !!q.filled && !!q.quiet && ['dis.notBooked', 'dis.done', 'dis.read', 'dis.usePlan'].includes(q.quiet.press);

export interface Asks {
  /** On a phone several questions, or one with ATC over it, leave no sky free of words: the drawings behind the weather step aside, its words stay. */
  full: boolean;
  /** Small steps hang from the line, or several questions stand at once. */
  tight: boolean;
  buttons: ReactNode[];
  /** Several that stand at once, each with its sentence and its presses. */
  questions: Bands['asks'];
  press: (kind: Kind, button: StageButton) => ReactNode;
  steps: LineProps['steps'];
  /** A step waits for a press of the pilot. */
  waits: boolean;
  activity: LineProps['activity'];
  /** Under the list of a stop. */
  underList: (list: StageList) => ReactNode;
  panels: ReactNode;
}

export function useDispatch({ sentence, buttons, step, atc, stop, ways: { outs } }: StageDrawing, { told, lost, place, actions, front, onEnding }: Pick<PageProps, 'told' | 'lost' | 'place' | 'actions' | 'front' | 'onEnding'>): Asks {
  const running = useSyncExternalStore(actions.subscribe, actions.running), phone = usePhone(), low = useLowPhone(), go = useContext(PlacesContext), { open: report } = useContext(ReportContext), toast = useContext(ToastContext), outside = useOutside(actions), chain = useChain(actions), early = useEarly(actions, 'dis.read');
  const [open, setOpen] = useState<Open | null>(null), [sure, setSure] = useState<AskPress | null>(null), opener = useRef<HTMLElement>(null), close = () => setOpen(null);
  const run = (b: AskPress) => {
    switch (b.press) {
      case 'more.bring': return front.bring(b.args.ask as string);
      case 'dis.later': return front.putAway(b.args.flight as string);
      case 'plg.toPlugins': return go('settings', { plugin: b.args.plugin as string });
      case 'report.open': return report('problem');
      default: return chain.run(b);
    }
  };
  // On a phone the presses lie under the thumb: one that can't be taken back asks once more.
  const pressed = (b: AskPress) => { if (phone && b.again) setSure(b); else run(b); };
  const busy = (b: AskPress) => (chain.at ? b.press === chain.at : running.some((r) => r.id === b.press));
  const off = (b: AskPress) => b.disabled || (!!chain.at && !busy(b)) || (!busy(b) && running.length > 0 && (actions.waits as (id: PressId, args: unknown) => boolean)(b.press as PressId, b.args));
  const press = (kind: Kind, b: AskPress, key: string = kind) => <Button key={key} kind={kind} start={kind === 'link'} icon={b.icon ?? undefined} press={b.press} disabled={off(b)} busy={busy(b)} onPress={() => pressed(b)}>{b.label}</Button>;
  const here = (b: StageButton | null): b is StageButton => !!b && may(b.press as PressId, place);

  const asked: Asked[] = (step?.questions ?? [{ key: ONE, sentence, ...buttons, ways: step?.ways ?? [], copies: step?.copies ?? [], wrong: !!step?.wrong }]).map(({ sentence: said, ...q }): Asked => {
    const ways = q.ways.filter(here), all: AskPress[] = [...ways, ...(q.wrong ? [{ press: 'report.open', label: 'Report a problem', icon: 'external', args: {}, disabled: lost }] : [])];
    // One of several has its other press beside it as a link, as the only one has from the model.
    const alone = q.key !== ONE && all.length === 1;
    return { ...q, text: said?.text ?? '', filled: here(q.filled) ? q.filled : null, quiet: here(q.quiet) ? q.quiet : null, ways: alone ? [] : all, link: q.key === ONE ? (here(buttons.link) ? buttons.link : null) : alone ? all[0] : null };
  }), many = asked.length > 1 || !!step?.questions;
  // Without a step nothing is asked: what stands there then is no answer.
  const answers = asked.map((q) => (!step ? [] : [q.filled, q.quiet, q.link, ...q.ways]).filter((b) => b !== null));
  useAsked(JSON.stringify([step?.act, asked.map((q, i) => [q.key, answers[i].map((b) => [b.press, b.args])])]), new Set(step ? [...answers.flat().map((b) => b.press), panels.ways.press, panels.values.press] : []));
  const isOpen = (panel: Open['panel'], of: string) => open?.panel === panel && open.of === of;
  /** The button of a panel, in its own question. */
  const at = (of: string, id: string) => ([...document.querySelectorAll<HTMLElement>('.wl-app-shell__ask')].find((e) => e.dataset.ask === of) ?? document).querySelector<HTMLElement>(`[data-press="${id}"]`);
  const opens = (panel: Panel, of: string, { press: id, label, icon } = panels[panel]) => (
    <Button key={panel} kind="quiet" icon={icon} press={id} opens={isOpen(panel, of)} onPress={() => { opener.current = at(of, id); setOpen(isOpen(panel, of) ? null : { panel, of }); }}>{label}</Button>
  );
  const drawnOf = (q: Asked, first: boolean) => {
    const stand = panelsOf(q), two = stand.map((p) => opens(p, q.key)), answered = besideFilled(q, phone && !many);
    const all = [
      // One filled button on the page: that of the first.
      ...(answered ? [<div className="wl-app-shell__pair" key="answers">{press(first ? 'filled' : 'quiet', q.filled!, 'filled')}{press('quiet', q.quiet!)}</div>]
        : [...(q.filled ? [press(first ? 'filled' : 'quiet', q.filled, 'filled')] : []), ...(q.quiet ? [press('quiet', q.quiet)] : [])]),
      ...(two.length > 1 && !many ? [<div className="wl-app-shell__pair" key="pair">{two}</div>] : two), ...(q.link ? [press('link', q.link)] : []),
    ];
    // Of the apps the way on without one stands under the two.
    if (phone && step?.act === 'act.start' && !many && q.link && all.length === 3 && two.length === 1) return [<div className="wl-app-shell__pair" key="pair">{all.slice(0, 2)}</div>, all[2]];
    return phone && !!step && !many && !answered && all.length === 2 && two.length < 2 ? [<div className="wl-app-shell__pair" key="pair">{all}</div>] : all;
  };
  const drawn = many ? (['quiet', 'link'] as const).flatMap((kind) => { const b = buttons[kind]; return here(b) ? [press(kind, b)] : []; }) : drawnOf(asked[0], true);
  // Today's "Stop": the same question as in More, which says what goes and what stays. Nothing is sent before it is answered.
  const ends = stop && (stop.kind === 'cancel' ? 'more.cancel' : 'more.end'), halt = ends && may(ends, place) ? [<Button key="stop" kind="link" start icon="x" press={ends} onPress={() => onEnding(stop)}>Stop Dispatch</Button>] : [];
  // On a phone it shares the row of a link. A button keeps its width, so that its words stay on one line.
  const beside = phone && !many && halt.length > 0 && drawn[drawn.length - 1]?.key === 'link';
  const filledIn = asked.findIndex((q) => q.filled);
  const pressRows = step?.questions?.map((_, i) => drawnOf(asked[i], i === filledIn)) ?? [];
  // With several questions it has a row of its own under them all, away from the press that clears one. A low phone has no room for that row: there it
  // stands at the other end of the first row that has one press alone, which is not the filled one.
  const shared = low && halt.length > 0 ? pressRows.findIndex((r) => r.length === 1 && r[0].key !== 'filled') : -1;
  const questions = step?.questions?.map((q, i) => ({ key: q.key, name: q.sentence.text, sentence: drawSentence(q.sentence, lost, phone), presses: i === shared ? [...pressRows[i], ...halt] : pressRows[i], apart: i === shared }));
  const copy = async (name: string, text: string) => {
    // A clipboard that refuses, as on a phone in the home network, says nothing: "Copied" would be untrue.
    try { await navigator.clipboard.writeText(text); } catch { return; }
    toast({ title: `${name} copied`, body: text });
  };

  const rows = (steps: readonly SmallStep[]) => steps.map(({ asks: _, app: __, said: ___, ...s }) => s);
  const under = underStop(step, phone, sentence?.text, sentence?.second), listed = (step?.steps.length ?? 0) > 1;
  const steps: LineProps['steps'] = under ? {
    ...under, words: wordsOf(step!.act), steps: rows(under.steps),
    ...(listed && { onAll: () => { opener.current = document.querySelector('[data-press="steps.all"]'); setOpen({ panel: 'steps', of: ONE }); } }),
  } : null;

  // What a panel belongs to is gone: it closes, and does not open again by itself.
  const of = open && asked.find((q) => q.key === open.of), there = !open || (open.panel === 'steps' ? listed : !!of && panelsOf(of).includes(open.panel));
  useEffect(() => { if (!there) close(); }, [there]);
  const its = sure && asked.find((q) => [...q.ways, q.filled, q.quiet, q.link].some((b) => b?.press === sure.press && b.label === sure.label && b.args.ask === sure.args.ask)), still = !!its;
  useEffect(() => { if (sure && !still) setSure(null); }, [still]);
  const menu = (of?.ways ?? []).map((b): MenuItem => ({ icon: b.icon ?? 'check', text: b.label, press: b.press, disabled: off(b) || busy(b), onPress: () => pressed(b) }));
  const values = (of?.copies ?? []).flatMap(({ name, shown, copied }): MenuItem[] => (copied === null ? [] : [{ icon: 'copy', text: name, note: shown, press: 'dis.copy', onPress: () => void copy(name, copied) }]));
  // What is pressed there after them, which nobody copies.
  const then = (of?.copies ?? []).filter((c) => c.copied === null);
  // Of several the menu says which one it answers.
  const titled = (panel: Panel) => (many && of ? { title: of.text, heading: true } : { title: panels[panel].label });
  const charts = outs.find((w) => w.press === 'out.charts');
  return {
    tight: !!under || many || asked.some((q) => besideFilled(q, phone)), full: phone && !!step && (many || !!atc), buttons: beside ? [...drawn.slice(0, -1), <div className="wl-app-shell__pair" data-links key="stop">{drawn[drawn.length - 1]}{halt}</div>] : [...drawn, ...(shared < 0 ? halt : [])], questions, press, steps, waits: !!under?.steps.some((s) => s.asks), activity: step?.moves ? { ...step.moves, work: step.work } : null,
    underList: ({ presses = [], charts: led, ofp }) => {
      const its = presses.filter(here);
      return its.length > 0 || (led && charts) || ofp ? (
        <>
          {its.map((b) => b.press === 'dis.read' && early !== null ? <p key={b.press} className="wl-more-list__wait" role="status">{early}</p> : <Button key={b.press} kind="link" icon={b.icon ?? undefined} press={b.press} disabled={off(b)} busy={busy(b)} onPress={() => pressed(b)}>{b.label}</Button>)}
          {led && charts?.href && <OutLink className="wl-button wl-button--link" href={charts.href} press="out.charts" onOpen={() => void outside('out.charts', { flight: charts.args.flight as string })}>{charts.text}</OutLink>}
          {ofp && <OfpLink ofp={ofp} actions={actions} />}
        </>
      ) : undefined;
    },
    panels: (
      <>
        <Popover anchor={opener} open={open?.panel === 'ways' && there} onClose={close} {...titled('ways')} close="Close" narrow list><Menu label={panels.ways.label} items={menu} onClose={close} /></Popover>
        <Popover anchor={opener} open={open?.panel === 'values' && there} onClose={close} {...titled('values')} close="Close" narrow list><Menu label={panels.values.label} items={values} onClose={close} />{then.map((c) => <p className="wl-page-around__then" key={c.name}>{c.name} <b>{c.shown}</b></p>)}</Popover>
        <Popover anchor={opener} open={open?.panel === 'steps' && there} onClose={close} title={wordsOf(step?.act).all} heading close="Close">{step && <MoreList rows={step.steps.map((s) => ({ label: s.name, text: s.said ?? wordsOf(step.act).states[s.state], app: s.app }))} names />}</Popover>
        <Popover anchor={opener} open={still} onClose={() => setSure(null)} title={`${sure?.label ?? ''}?`} heading close="Close">
          {sure && <div className="wl-page-around__sure">{many && <p>{its?.text}</p>}<p>It can't be taken back.</p><Button kind="quiet" press="dis.again" onPress={() => setSure(null)}>Go back</Button><Button press={sure.press} disabled={off(sure)} onPress={() => { setSure(null); run(sure); }}>{sure.label}</Button></div>}
        </Popover>
      </>
    ),
  };
}
