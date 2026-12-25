// The history of the network at the foot of the flights: its offer, the read, the preview, and what was brought in. Nothing is asked of the
// network, kept or taken out without a press.
import { useCallback, useState, useSyncExternalStore } from 'react';
import type { HistoryState } from '../../state.ts';
import { broughtIn, offerOf, removal, type Fact, type HistoryPress, type ReadStep } from '../../stage/history.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { Dialog } from '../../ui/overlay/Dialog.tsx';
import { useHistory } from '../../useHistory.ts';
import type { Outcome } from '../../wire/actions.ts';
import { Measured } from './Measured.tsx';
import type { TabProps } from './tab.ts';

/** The answer of a press as today's state of the history takes it. What was not sent, or has no words, ends without a sentence. */
const answered = async (press: Promise<Outcome<HistoryState>>): Promise<HistoryState> => {
  const outcome = await press;
  if (outcome.end === 'done') return outcome.answer;
  throw new Error(outcome.end === 'refused' ? outcome.says : '');
};

const Facts = ({ facts }: { facts: Fact[] }) => <ul className="wl-page-logbook__facts">{facts.map(({ id, ...f }) => <li className="wl-page-logbook__fact" key={id}><Value wire="hist.facts" {...f} state={f.sign ? 'sign' : 'ok'} /></li>)}</ul>;

/** `bare`: the page around it has said what it is about. */
export interface HistoryProps extends Pick<TabProps, 'lost' | 'actions' | 'again' | 'network' | 'history'> { view: Pick<TabProps['view'], 'imported' | 'now'>; bare?: boolean }

export function History({ view, lost, actions, again, network, history: look, bare = false }: HistoryProps) {
  const [asking, setAsking] = useState(false), running = useSyncExternalStore(actions.subscribe, actions.running);
  const read = useCallback(() => answered(actions.press('hist.read')), [actions]), drop = useCallback(() => answered(actions.press('hist.drop')), [actions]);
  const history = useHistory({ history: look, readHistory: read, dropHistory: drop, bringIn: (preview) => answered(actions.press('hist.bring', { preview })), removeHistory: () => answered(actions.press('hist.remove')) }, again);
  const { state } = history, on = running.some((r) => r.id.startsWith('hist.'));

  const press = ({ press: id, text, preview }: HistoryPress, kind: 'filled' | 'quiet' | 'link' = 'quiet') => {
    const run = () => {
      if (id === 'hist.bring') return history.bringIn(preview);
      return id === 'hist.read' ? history.read() : id === 'hist.drop' ? history.drop() : network();
    };
    return <Button key={id + text} kind={kind} press={id} disabled={(lost && id !== 'hist.id') || on} busy={running.some((r) => r.id === id)} onPress={run}>{text}</Button>;
  };
  const step = ({ reading, lines, alert, caption, facts }: ReadStep) => (
    <>
      {reading && (
        <div className="wl-page-logbook__reading" data-act="act.history">
          <Sentence tone="working" icon="import" share={reading.share} work={!lost && !history.unanswered}>{reading.text}</Sentence>
          <span className="wl-page-logbook__quiet">{reading.count}</span>
        </div>
      )}
      {lines.map((text) => <p key={text}>{text}</p>)}
      {alert && <Sentence tone="caution" icon="needs-you">{alert}</Sentence>}
      {caption && <h3 className="wl-page-logbook__quiet">{caption}</h3>}
      {facts && <Facts facts={facts} />}
    </>
  );
  const refused = history.problem && <Sentence tone="failed" icon="failed">{history.problem}</Sentence>;

  const { imported } = view;
  if (imported) {
    const told = broughtIn(imported, view.now, state);
    return (
      <section className="wl-page-logbook__group" aria-label={told.title} data-v="hist.in">
        <div className="wl-page-logbook__head"><h2 className="wl-page-logbook__title">{told.title}</h2><Measured {...told.how} /></div>
        {told.lines.map((text) => <p className="wl-page-logbook__text" key={text}>{text}</p>)}
        <Facts facts={told.facts} />
        {told.step && <div className="wl-page-logbook__group" data-v="hist.preview">{step(told.step)}</div>}
        {refused}
        <div className="wl-page-logbook__presses">
          {told.step ? <>{told.step.main && press(told.step.main)}{told.step.leave && press(told.step.leave, 'link')}</> : press(told.again)}
          <Button kind="link" press="hist.ask" disabled={lost || on} busy={running.some((r) => r.id === 'hist.remove')} onPress={() => setAsking(true)}>{removal.ask}</Button>
        </div>
        {asking && (
          <Dialog title={removal.title} onClose={() => setAsking(false)}
            actions={[{ text: removal.keep, press: 'hist.keep', onPress: () => setAsking(false) }, { text: removal.ask, press: 'hist.remove', danger: true, disabled: lost, onPress: () => { setAsking(false); history.remove(); } }]}>{removal.body(imported)}</Dialog>
        )}
      </section>
    );
  }
  if (!state) return refused || null;
  const offer = offerOf(state);
  return (
    <section className="wl-page-logbook__group" aria-label={offer.title} data-v="hist.offer">
      {!bare && <h2 className="wl-page-logbook__title">{offer.title}</h2>}
      <p className="wl-page-logbook__text">{offer.body}</p>
      <div className="wl-page-logbook__group" data-v={state.state === 'idle' ? undefined : 'hist.preview'}>{step(offer)}</div>
      {refused}
      <div className="wl-page-logbook__presses">{offer.main && press(offer.main)}{offer.leave && press(offer.leave, 'link')}</div>
    </section>
  );
}
