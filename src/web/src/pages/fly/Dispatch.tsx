// The presses of the step in front, its small steps under its stop, and what moves on the line. It draws what the stage model gives: a press
// goes out once, through the maps, and none is offered while another of the flight is on its way.
import { useContext, useEffect, useRef, useState, useSyncExternalStore, type ReactNode } from 'react';
import { PlacesContext } from '../../places.ts';
import type { AskPress } from '../../stage/asks.ts';
import { counting } from '../../stage/debrief/held.ts';
import { ownRow } from '../../ui/lib/inPlace.ts';
import type { StageButton } from '../../stage/buttons.ts';
import type { StageDrawing } from '../../stage/model.ts';
import type { StageList } from '../../stage/more.ts';
import type { SmallStep } from '../../stage/step.ts';
import { Button } from '../../ui/base/Button.tsx';
import { MoreList } from '../../ui/base/MoreList.tsx';
import type { LineProps } from '../../ui/line/Line.tsx';
import { useLowPhone, usePhone, useSmallPc } from '../../ui/lib/phone.ts';
import { hasPresses, StepNote, useAskRow, type Note, type StepPress } from '../../ui/base/StepNote.tsx';
import { Menu, type MenuItem } from '../../ui/overlay/Menu.tsx';
import { Popover } from '../../ui/overlay/Popover.tsx';
import { ReportContext } from '../../useReport.ts';
import { ToastContext } from '../../useToast.ts';
import { may } from '../../wire/place.ts';
import type { PressId } from '../../wire/presses/index.ts';
import type { Stage as Bands } from '../../ui/shell/AppShell.tsx';
import { OfpLink, OutLink, useOutside } from '../outside.tsx';
import type { PageProps } from '../registry.ts';
import { drawSentence, sentenceProps, useEarly } from '../stageParts.tsx';
import { useInPlace, useRowIds, useSlots } from '../useSlots.ts';
import { useChain } from './chain.ts';
import { useOneReport } from './oneReport.ts';
import { useAsked } from './useAsked.ts';
import { askedOf, awayOf, haltOf, NOT_ON_A_PHONE, notesOf, ONE, underStop, VALUES, wordsOf } from './steps.ts';

/** What is open, and for which question. */
interface Open { panel: 'values' | 'steps'; of: string }

export interface Asks {
  /** On a phone several questions, or one with ATC over it, leave no sky free of words: the drawings behind the weather step aside, its words stay. */
  full: boolean;
  /** Small steps hang from the line, or several questions stand at once. */
  tight: boolean;
  buttons: ReactNode[];
  /** The presses of the one that is asked, which stand with its sentence. Null while it is one of the `questions`. */
  note: Note | null;
  /** Several that stand at once, each with its sentence and its presses, or the one that counts down. */
  questions: Bands['asks'];
  press: (kind: 'quiet', button: StageButton) => ReactNode;
  steps: LineProps['steps'];
  /** A step waits for a press of the pilot. */
  waits: boolean;
  activity: LineProps['activity'];
  /** Under the list of a stop. */
  underList: (list: StageList) => ReactNode;
  panels: ReactNode;
}

export function useDispatch({ sentence, buttons, step, atc, stop, going, ways: { outs } }: StageDrawing, { told, lost, place, actions, front, onEnding }: Pick<PageProps, 'told' | 'lost' | 'place' | 'actions' | 'front' | 'onEnding'>): Asks {
  const running = useSyncExternalStore(actions.subscribe, actions.running), phone = usePhone(), low = useLowPhone(), smallPc = useSmallPc(), go = useContext(PlacesContext), { open: report } = useContext(ReportContext), toast = useContext(ToastContext), outside = useOutside(actions), chain = useChain(actions), early = useEarly(actions, 'dis.read');
  const [open, setOpen] = useState<Open | null>(null), [sure, setSure] = useState<AskPress | null>(null), opener = useRef<HTMLElement>(null), close = () => setOpen(null);
  const mayAnswer = useOneReport();
  const run = (b: AskPress) => {
    if ((b.press === 'fly.reportSent' || b.press === 'fly.withoutReport') && !mayAnswer(b.args.flight as string)) return;
    switch (b.press) {
      case 'more.bring': return front.bring(b.args.ask as string);
      case 'dis.later': return front.putAway(b.args.flight as string);
      case 'emg.next': return front.look({ near: b.args.icao as string });
      case 'emg.all': return front.look({ everything: b.args.flight as string | null, near: null });
      case 'plg.toPlugins': return go('settings', { plugin: b.args.plugin as string });
      case 'report.open': return report('problem');
      default: return chain.run(b);
    }
  };
  // On a phone the presses lie under the thumb: one that can't be taken back asks once more.
  const pressed = (b: AskPress, of = ONE) => { if (phone && b.again) { opener.current = at(of, b.press); setSure(b); } else run(b); };
  const busy = (b: AskPress) => !!b.busy || (chain.at ? b.press === chain.at : running.some((r) => r.id === b.press));
  const off = (b: AskPress) => b.disabled || (!!chain.at && !busy(b)) || (!busy(b) && running.length > 0 && (actions.waits as (id: PressId, args: unknown) => boolean)(b.press as PressId, b.args));
  const press = (kind: 'quiet', b: AskPress) => <Button kind={kind} icon={b.icon ?? undefined} press={b.press} name={b.name} disabled={off(b)} busy={busy(b)} onPress={() => pressed(b)}>{b.label}</Button>;
  const here = (b: StageButton | null): b is StageButton => !!b && may(b.press as PressId, place);

  const asked = askedOf({ sentence, buttons, step }, here), many = !!step?.questions;
  // Without a step nothing is asked: what stands there then is no answer.
  const answers = asked.map((q) => (!step ? [] : [q.filled, q.quiet, ...q.answers, ...q.ways]).filter((b) => b !== null));
  useAsked(JSON.stringify([step?.act, going?.key, asked.map((q, i) => [q.key, answers[i].map((b) => [b.press, b.args])])]), new Set(step ? [...answers.flat().map((b) => b.press), VALUES.press, 'report.open'] : going ? [...going.presses.map((b) => b.press), ...(going.where ? ['going.yes', 'going.other'] : [])] : []));
  const isOpen = (panel: Open['panel'], of: string) => open?.panel === panel && open.of === of;
  /** A button in its own question. */
  const at = (of: string, id: string) => ([...document.querySelectorAll<HTMLElement>('.wl-app-shell__ask')].find((e) => e.dataset.ask === of) ?? document).querySelector<HTMLElement>(`[data-press="${id}"]`);
  const own = (b: StageButton, of: string): StepPress => {
    const { press: id, label, name, icon } = b;
    if (id !== VALUES.press) return { press: id, label, ...(name && { name }), icon, disabled: off(b), busy: busy(b), onPress: () => pressed(b, of) };
    return { press: id, label, icon, opens: isOpen('values', of), onPress: () => { opener.current = at(of, id); setOpen(isOpen('values', of) ? null : { panel: 'values', of }); } };
  };
  // Nothing is sent before its question is answered.
  const ends = haltOf(stop), halt: StepPress[] = ends && here(ends) ? [{ press: ends.press, label: ends.label, icon: ends.icon, onPress: () => onEnding(stop!) }] : [];
  // One that stands alone keeps its name here, so that it stays in its row when what stood beside it ends.
  const rows = useInPlace(asked.flatMap(({ key: of, quiet, filled, answers: equal, below }, i) => { const said = step?.questions ? step.questions[i].sentence : sentence; return said ? [{ key: many ? of : step?.key ?? 'stage', presses: [quiet, ...(below ? [filled, ...equal] : [])].filter((b) => b !== null), i, said }] : []; }));
  // A countdown beside one question leaves all its presses where they stand.
  const base = rows.filter((q) => !(many && ownRow(q.key, counting(q)))), several = base.length > 1, lone = base[0]?.i ?? 0, end = base.at(-1)?.i ?? 0;
  // With several questions it has a row of its own under them all, away from the press that clears one. A low phone has no room for that row: there it is the last way out of the last one.
  const apart = several && !low;
  const notes = notesOf(asked, lost).map(({ filled, quiet, answers: equal, outs }, i): Note => {
    const of = asked[i].key, all = (list: StageButton[]) => list.map((b) => own(b, of));
    return { filled: filled && own(filled, of), quiet: quiet && own(quiet, of), answers: all(equal), below: asked[i].below, outs: { on: all(outs.on.filter((b) => !phone || !NOT_ON_A_PHONE.includes(b.press))), without: all(outs.without), stop: [...all(outs.stop), ...(!apart && i === end ? halt : [])] } };
  });
  const slots = useSlots(rows), inRows = (!!slots || (!!step && rows.length > 0)) && !going, stand = slots ?? rows.map((q) => ({ key: q.key, q, gone: null })), ids = useRowIds(stand.map((x) => x.key)), row = useAskRow();
  const questions = inRows ? stand.map(({ key, q, gone }, n) => row({
    key, id: ids[n], alone: stand.length === 1, said: q && sentenceProps(q.said, lost, phone && (many || !!atc)), note: q ? notes[q.i] : {}, whole: !!q && (several || !!notes[q.i].below), counts: !!q && counting(q), late: stand.length > 1 && ownRow(gone?.q.key ?? key, !!gone || (!!q && counting(q))),
    gone: gone && { said: drawSentence(gone.q.said, true), press: own(gone.q.presses[0], key) },
  })) : undefined;
  const links = (all: StepPress[]) => all.map(({ press: id, label, icon, ...p }) => <Button key={id} kind="link" start icon={icon ?? undefined} press={id} {...p}>{label}</Button>);
  // Without a sentence there are no words for the links to stand under.
  const bare = !sentence && !phone ? links([...notes[lone].outs!.on!, ...notes[lone].outs!.without!, ...notes[lone].outs!.stop!]) : [];
  const away = awayOf(asked), held = inRows && rows.some((q) => q.i === lone && counting(q)), edge: Note = { ...(!several && !notes[lone].below && { ...notes[lone], ...(held && { quiet: null }) }), ...(away && { quiet: own(away, ONE) }) }, atEdge = hasPresses(edge, phone) ? [<StepNote key="presses" {...edge} part="presses" />] : [];
  const beside = many ? [...(here(buttons.quiet) ? [press('quiet', buttons.quiet)] : []), ...links(here(buttons.link) ? [own(buttons.link, ONE)] : [])] : [];
  const drawn = several ? [...atEdge, ...beside, ...links(apart ? halt : [])] : [...beside, ...atEdge, ...bare];
  const copy = async (name: string, text: string) => {
    // A clipboard that refuses, as on a phone in the home network, says nothing: "Copied" would be untrue.
    try { await navigator.clipboard.writeText(text); } catch { return; }
    toast({ title: `${name} copied`, body: text });
  };

  const under = underStop(step, phone || (smallPc && 'small'), sentence?.text, sentence?.second), listed = (step?.steps.length ?? 0) > 1;
  const steps: LineProps['steps'] = under ? {
    ...under, words: wordsOf(step!), steps: under.steps.map(({ app: _, ...s }) => s),
    ...(listed && { onAll: () => { opener.current = document.querySelector('[data-press="steps.all"]'); setOpen({ panel: 'steps', of: ONE }); } }),
  } : null;

  // What a panel belongs to is gone: it closes, and does not open again by itself.
  const of = open && asked.find((q) => q.key === open.of), there = !open || (open.panel === 'steps' ? listed : !!of?.copies.length);
  useEffect(() => { if (!there) close(); }, [there]);
  const its = sure && asked.find((q) => [...q.ways, q.filled, q.quiet].some((b) => b?.press === sure.press && b.label === sure.label && b.args.ask === sure.args.ask)), still = !!its;
  useEffect(() => { if (sure && !still) setSure(null); }, [still]);
  const values = (of?.copies ?? []).flatMap(({ name, shown, copied }): MenuItem[] => (copied === null ? [] : [{ icon: 'copy', text: name, note: shown, press: 'dis.copy', onPress: () => void copy(name, copied) }]));
  // What is pressed there after them, which nobody copies.
  const then = (of?.copies ?? []).filter((c) => c.copied === null);
  // Of several the menu says which one it answers.
  const titled = many && of ? { title: of.text, heading: true } : { title: VALUES.label };
  const charts = outs.find((w) => w.press === 'out.charts');
  return {
    tight: !!under || many || (phone && !!step && !!atc), full: phone && !!step && (many || !!atc), buttons: drawn, note: inRows ? null : notes[lone], questions, press, steps, waits: !!step && !step.work && asked.some((q) => q.filled), activity: step?.moves ? { ...step.moves, work: step.work } : null,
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
        <Popover anchor={opener} open={open?.panel === 'values' && there} onClose={close} {...titled} close="Close" narrow list><Menu label={VALUES.label} items={values} onClose={close} />{then.map((c) => <p className="wl-page-around__then" key={c.name}>{c.name} <b>{c.shown}</b></p>)}</Popover>
        <Popover anchor={opener} open={open?.panel === 'steps' && there} onClose={close} title={wordsOf(step).all} heading close="Close">{step && <MoreList rows={step.steps.map((s) => ({ label: s.name, text: s.said ?? wordsOf(step).states[s.state], app: s.app }))} names />}</Popover>
        <Popover anchor={opener} open={still} onClose={() => setSure(null)} title={`${sure?.label ?? ''}?`} heading close="Close">
          {sure && <div className="wl-page-around__sure">{many && <p>{its?.text}</p>}<p>It can't be taken back.</p><Button kind="quiet" press="dis.again" onPress={() => setSure(null)}>Go back</Button><Button press={sure.press} disabled={off(sure)} onPress={() => { setSure(null); run(sure); }}>{sure.label}</Button></div>}
        </Popover>
      </>
    ),
  };
}
