// What the top of a flight opens when it is pressed: under one of its values the flights before it, and inside a part of its evening what it was made of.
import { useCallback, useRef, type ReactNode } from 'react';
import { chosenWords as words, dotsSay, type Chosen } from '../../stage/insights/chosen.ts';
import { insideOf, insideWords, needsPage } from '../../stage/insights/inside.ts';
import type { PartId } from '../../stage/insights/slip.ts';
import type { FlightPage } from '../../state.ts';
import { readingWords } from '../../reading.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Icon } from '../../ui/base/Icon.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { TrendLine } from '../../ui/data/TrendLine.tsx';
import { Steps } from './EveningParts.tsx';
import { isMade, type TabProps } from './tab.ts';
import { useKept, useReading } from './useKept.ts';
import { useRead } from './useRead.ts';

export type Wire = 'ins.last' | 'fl';

export function Explored({ chosen, wire, id, down }: { chosen: Chosen; wire: Wire; id: string } & Pick<TabProps, 'down'>) {
  const [picked, pick] = useKept<string | null>('last.dot', null), { last } = chosen;
  return last && (
    <div className="wl-page-insights__explored" data-v={`${wire}.dots`}>
      <p className="wl-page-logbook__quiet">{last.title}</p>
      <TrendLine form={words.form} signs={words.signs} label={dotsSay(last.title)} head={last.head} points={last.points} side={last.side} scale={last.scale} goal={last.goal} value={last.points.some((p) => p.id === picked) ? picked! : id}
        press={`${wire}.dots.pick`} onPick={pick} onOpen={(flight) => down({ tab: 'logbook', flight })} open={{ text: words.open, press: `${wire}.dots.open` }} stays={id} />
    </div>
  );
}
/** From a pressed value to its question, and back. */
export function Ways({ chosen: { ask }, wire, different, back, down }: { chosen: Chosen; wire: Wire; /** Something was different on it. */ different: boolean; back: () => void } & Pick<TabProps, 'down'>) {
  return (
    <div className="wl-page-insights__ways">
      {ask && isMade({ tab: 'home', q: ask.q }) && <Button kind="link" start press={`${wire}.ask`} onPress={() => down({ tab: 'home', q: ask.q })}>{ask.text}<Icon name="chevron-right" size={18} /></Button>}
      <Button kind="link" start press={`${wire}.different`} onPress={back}>{different ? words.back : words.first}</Button>
    </div>
  );
}

const never = () => new Promise<never>(() => {});
/** `page`: the page of the flight, where it is there already. Else it is read once a part is opened. */
export function Inside({ part, wire, id, of, page: given, newest, flightPage, lost, down }: { part: PartId | 'stand' | null; wire: Wire; id: string; of: Parameters<typeof insideOf>[1]; page?: FlightPage; newest: string } & Pick<TabProps, 'flightPage' | 'lost' | 'down'>): ReactNode {
  const asked = useRef(false);
  asked.current ||= !given && part !== null && needsPage(part);
  const wanted = asked.current, { told, failed, again } = useRead(useCallback(() => (wanted ? flightPage(id) : never()), [wanted, flightPage, id]), newest);
  const page = given ?? told, reading = wanted && !page && !failed;
  useReading(reading);
  if (part === null) return null;
  const { steps, rows, notes } = insideOf(part, of, page), waits = !page && needsPage(part);
  return (
    <div className="wl-page-insights__inside" data-v={`${wire}.inside`}>
      {steps && <Steps {...steps} />}
      {rows.length > 0 && (
        <dl>{rows.map((r) => (
          <div className="wl-page-insights__piece" key={r.id}>
            <dt className="wl-page-logbook__quiet">{r.name}</dt>
            <dd><b>{r.text}</b>{r.under && <> <span className="wl-page-logbook__quiet">{r.under}</span></>}{r.way && isMade({ tab: 'logbook', set: r.way.set }) && <> <Button kind="link" beside press={`${wire}.flights`} onPress={() => down({ tab: 'logbook', set: r.way!.set })}>{r.way.text}</Button></>}</dd>
          </div>
        ))}</dl>
      )}
      {notes.map((text) => <p className="wl-page-logbook__quiet" key={text}>{text}</p>)}
      {waits && reading && <Sentence tone="working" icon="logbook" work={!lost}>{readingWords('logbook')}</Sentence>}
      {waits && failed && (
        <div className="wl-page-logbook__group">
          <Sentence tone="failed" icon="failed" second={failed}>{insideWords.unread}</Sentence>
          <div><Button kind="quiet" press={`${wire}.inside.again`} disabled={lost} onPress={again}>{insideWords.again}</Button></div>
        </div>
      )}
    </div>
  );
}
