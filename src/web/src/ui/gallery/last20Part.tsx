import { useState } from 'react';
import { Button } from '../base/Button.tsx';
import { LeadValue } from '../base/LeadValue.tsx';
import { Sentence } from '../base/Sentence.tsx';
import { TrendLine, type TrendLineProps, type TrendPoint } from '../data/TrendLine.tsx';
import { useShown } from '../lib/shown.ts';
import { nothing } from './bookParts.tsx';

type Beside = Pick<TrendLineProps, 'side' | 'signs'>;
/** The last 20 landings, from data that was worked out once. The tests of the two scenes that draw it hold it to the page. In the title and in `label` a # stands for the count. */
export interface Last20Data {
  words: { title: string; depth: string; band: string; open: string };
  chart: Omit<TrendLineProps, 'label' | 'points' | 'value' | 'press' | 'onPick'>;
  label: string;
  points: TrendPoint[]; all: Beside; few: Beside;
  /** What leads for each of them. */
  leads: Record<string, { label: string; figure: string | null; unit?: string; sign?: string; say: string | null }>;
}

export function Last20Part({ words, chart, label, points, all, few: ten, leads }: Last20Data) {
  const [value, setValue] = useState(''), [place, { shown, few, line }] = useShown(points), chosen = shown.find((p) => p.id === value) ?? [...shown].reverse().find((p) => p.value !== null || p.other) ?? shown.at(-1)!, lead = leads[chosen.id];
  return (
    <section className="wl-page-insights__section" aria-labelledby="last-20" ref={place}>
      {line && (
        <div className="wl-page-logbook__lead">
          <LeadValue wire="log.lead" label={lead.label} figure={lead.figure} unit={lead.unit} state={lead.sign ? 'sign' : 'ok'} sign={lead.sign} />
          {lead.say && <div data-v="log.say"><Sentence>{lead.say}</Sentence></div>}
        </div>
      )}
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id="last-20">{words.title.replace('#', `${shown.length}`)}</h2>
        <Button kind="link" press="ins.20.depth" onPress={nothing}>{words.depth}</Button>
        <p className="wl-page-insights__sub">{words.band}</p>
      </div>
      <div data-v="log.trend"><div data-v="ins.20"><div data-v="ins.20.said">
        {line ? <TrendLine {...chart} {...(few ? ten : all)} label={(shown) => label.replace('#', `${shown}`)} points={points} value={chosen.id} press="log.pick" onPick={setValue} onOpen={nothing} open={{ text: words.open, press: 'log.landing' }} /> : <p>{chosen.said}</p>}
      </div></div></div>
    </section>
  );
}
