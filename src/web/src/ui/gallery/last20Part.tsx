import { useState } from 'react';
import { Button } from '../base/Button.tsx';
import { TrendLine, type TrendLineProps, type TrendPoint } from '../data/TrendLine.tsx';
import { useShown } from '../lib/shown.ts';
import { nothing } from './bookParts.tsx';

type Beside = Pick<TrendLineProps, 'side' | 'signs'>;
/** The last 20 landings, from data that was worked out once. The tests of the two scenes that draw it hold it to the page. In the title and in `label` a # stands for the count. */
export interface Last20Data {
  words: { title: string; one: string; depth: string; band: string; open: string };
  chart: Omit<TrendLineProps, 'label' | 'points' | 'value' | 'press' | 'onPick'>;
  label: string;
  points: TrendPoint[]; all: Beside; few: Beside;
  /** What is said under the chart of each of them. */
  leads: Record<string, { lead: string; say: string | null }>;
}

export function Last20Part({ words, chart, label, points, all, few: ten, leads }: Last20Data) {
  const [value, setValue] = useState(''), [place, { shown, few, line }] = useShown(points), chosen = shown.find((p) => p.id === value) ?? [...shown].reverse().find((p) => p.value !== null || p.other) ?? shown.at(-1)!, { lead, say } = leads[chosen.id];
  return (
    <section className="wl-page-insights__section" aria-labelledby="last-20" ref={place}>
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id="last-20">{line ? words.title.replace('#', `${shown.length}`) : words.one}</h2>
        <Button kind="link" press="ins.20.depth" onPress={nothing}>{words.depth}</Button>
      </div>
      <div data-v="log.trend"><div data-v="ins.20"><div data-v="ins.20.said">
        {line ? <TrendLine {...chart} {...(few ? ten : all)} label={(shown) => label.replace('#', `${shown}`)} points={points} value={chosen.id} press="log.pick" onPick={setValue} onOpen={nothing} open={{ text: words.open, press: 'log.landing' }} /> : <p>{chosen.said}</p>}
      </div></div></div>
      {line && <p><span data-v="log.lead">{lead}</span>{say && <> <span data-v="log.say">{say}</span></>}</p>}
      <p>{words.band}</p>
    </section>
  );
}
