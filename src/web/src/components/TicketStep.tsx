import { useContext, useState, type CSSProperties, type ReactNode } from 'react';
import type { PlanPost } from '../answer.ts';
import type { AskAction, AskProps } from '../askProps.ts';
import type { AskItem } from '../asks.ts';
import { withoutPress } from '../dispatchRun.ts';
import { simAskProps } from '../otherAsks.ts';
import { notUpWords, rowSays, runSays, startName } from '../startRun.ts';
import type { Snapshot } from '../state.ts';
import type { OpenStep } from '../ticket.ts';
import { usePlanAsk } from '../usePlanAsk.ts';
import { ReportContext } from '../useReport.ts';
import { Copies, Presses } from './AskPresses.tsx';
import { Icon } from './Icon.tsx';
import { VitalBox } from './VitalBox.tsx';
import { Status } from './Reading.tsx';
import { usePhone } from './ScenarioCards.tsx';
import { besideSays, simRow } from './StartingRun.tsx';

export interface StepProps {
  step: OpenStep; snapshot: Snapshot; busy: boolean; lost: boolean;
  post: (what: PlanPost) => void; onCopy: (text: string) => void; onFront: (id: string | null) => void;
  /** "Not this time" to the page's own ask to start the sim. */
  onDismissSim: () => void;
}

/** The open step of Dispatch: what happens now, what comes next, 3 or 4 values, and the ask of the step where the pilot is needed. */
export function TicketStep(props: StepProps) {
  const { step } = props;
  const run = props.snapshot.flight!.starting;
  const says = step.id === 'start' && run ? runSays(run, props.snapshot.flight!.start?.scenario) : null;
  // While the apps wait for the pilot's word, that press comes before any ask of the step.
  if (step.ask?.ask && !says?.press) return <Asked key={step.ask.id} item={step.ask} {...props} />;
  if (step.ask && !says?.press) return <Frame {...props} says={simAskProps(step.ask.title, props.onDismissSim)} now="wayPoint keeps listening for it." />;
  const press: AskAction[] = says?.press ? [{ words: says.press.words, primary: true, disabled: props.busy, go: () => props.post({ type: says.press!.type }) }] : [];
  return <Frame {...props} says={press.length ? { ...simAskProps('', () => {}), close: undefined, actions: press } : null} now={[step.id === 'start' && run ? notUpWords(run) : null, says?.line].filter(Boolean).join(' ') || step.now} reads={step.reads} />;
}

/** A step with the core's ask in it: the ask's own line and presses. */
function Asked({ item, ...props }: StepProps & { item: AskItem }) {
  const { snapshot, busy, lost, post, onCopy, onFront, step } = props;
  const ask = item.ask!;
  const says = usePlanAsk({ item, snapshot, busy, lost, post, onCopy, onBring: onFront });
  const line = ask.countdown ? String(says.line).replace(/ ?Press Stop.*$/, '') : withoutPress(String(says.line), says.actions.find((a) => a.primary)?.words);
  const differs = ask.differs;
  return (
    <Frame {...props} says={stopNamed(says)} reads={says.reads} ticks={says.ticks}
      now={differs ? differs.said : step.waits.length ? step.now : line || step.now}>
      {step.waits.length > 0 && line && <p className="ol-step__now">{line}</p>}
      {says.remind && <p className="ol-step__now">{says.remind}</p>}
      {differs && (
        <>
          <dl className="fx-compare">
            {[differs.here, differs.there].map((side) => <div key={side.name}><dt>{side.name}</dt><dd>{side.value || 'empty'}</dd></div>)}
          </dl>
          <p className="ol-step__now">{differs.then}</p>
        </>
      )}
    </Frame>
  );
}

/** The ticket's own foot has a Stop that ends the flight: here the word says what it stops. */
const stopNamed = (says: AskProps): AskProps => (says.seconds == null ? says
  : { ...says, actions: says.actions.map((a) => (a.words === 'Stop' ? { ...a, words: 'Stop the countdown' } : a)) });

function Frame({ step, snapshot, says, now, reads, ticks, children }: StepProps & {
  says: AskProps | null; now: string; reads?: boolean; ticks?: boolean; children?: ReactNode;
}) {
  const { open: report } = useContext(ReportContext);
  const phone = usePhone();
  const ask = step.ask?.ask;
  const wrong = step.tone === 'failed' || !!ask && (!!ask.stalled || !!ask.canRetry || ask.window === 'stopped' || ask.window === 'limited');
  const extra: AskAction[] = wrong ? [{ words: 'Report a problem', icon: 'external', go: () => report('problem') }] : [];
  const run = step.id === 'start' ? snapshot.flight!.starting : null;
  const steps = `Step ${step.number} of ${step.of}`;
  return (
    <section className={run ? 'ol-open ol-step ol-step--tools' : 'ol-open ol-step'} aria-label={`${steps}, ${step.title}`} data-tone={step.tone ?? undefined} style={{ '--share': 0.5 } as CSSProperties}>
      <div className="ol-open__line" aria-hidden="true"><i className="ol-pip" /></div>
      <div className="ol-step__say">
        <span className="ol-kicker">{steps}{step.tone === 'failed' ? ' · failed' : step.tone ? ' · your turn' : ''}</span>
        <h3 className="ol-step__title"><Icon name={step.icon} />{step.title}{says?.seconds != null && <span className="ol-ask__ring" role="timer" aria-label={`${says.seconds} seconds left`}>{says.seconds}</span>}</h3>
        <Status reads={reads} ticks={ticks} className="ol-step__now">{now}</Status>
        <p className="ol-step__next"><b>Next</b> {step.next}</p>
        {children}
        {says && <Copies says={says} folds={!phone} />}
        {(says || extra.length > 0) && (
          <div className="ol-step__ask">
            {says?.close && <span className="ol-ask__see"><Icon name={says.closeIcon ?? 'eye'} />{says.close}</span>}
            <Presses says={says ?? { tool: '', title: '', icon: '', tint: '', line: '', actions: [] }} extra={extra} down />
          </div>
        )}
      </div>
      {step.waits.length > 0 ? (
        <div className="ol-waits"><span className="ol-kicker">Comes with the plan</span><ul>{step.waits.map((w) => <li key={w}>{w}</li>)}</ul></div>
      ) : (step.values.length > 0 || run) && (
        <div className="ol-step__body">
          {step.values.length > 0 && (
            <div className="ol-values">
              <div className="ol-values__grid" data-one={run ? '' : undefined}>{step.values.map((v, i) => <VitalBox vital={v} key={v.key} alignEnd={i > 0} />)}</div>
              {step.group && <p className="ol-values__group"><span className="wp-vital__flag">plan</span> {step.group}</p>}
            </div>
          )}
          {run && <Apps snapshot={snapshot} />}
        </div>
      )}
    </section>
  );
}

const looks: Record<string, string> = { ok: 'ok', starting: 'running' };

/** The apps in their order, each with its state in words; GSX and Any2GSX start with the sim and stand last. */
function Apps({ snapshot }: { snapshot: Snapshot }) {
  const run = snapshot.flight!.starting!;
  const beside = besideSays(snapshot);
  const sim = simRow(snapshot);
  const [all, setAll] = useState(false);
  const phone = usePhone();
  // A phone has no room for a long list under the values: the first six stand, the rest is a press away.
  const shown = phone && !all && run.tools.length > 6 ? run.tools.slice(0, 6) : run.tools;
  return (
    <ul className="ol-tools" aria-label="Your apps">
      {shown.map((t, i) => {
        const says = rowSays(run, i, sim);
        return <li key={t.id} data-status={looks[says.status] ?? (says.status === 'failed' ? 'failed' : 'idle')}>{says.icon && <Icon name={says.icon} />}<b>{startName(t)}</b><span>{says.words}</span></li>;
      })}
      {shown !== run.tools ? <li><button type="button" className="ol-ask__more" onClick={() => setAll(true)}>{run.tools.length - 6} more</button></li>
        : beside && <li data-status={beside.icon ? 'idle' : 'ok'}>{beside.icon && <Icon name={beside.icon} />}<b>{beside.names}</b><span>{beside.words}</span></li>}
    </ul>
  );
}
