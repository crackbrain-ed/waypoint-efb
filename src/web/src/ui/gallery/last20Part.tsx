import { useState } from 'react';
import { Button } from '../base/Button.tsx';
import { TrendLine, type TrendLineProps, type TrendPoint } from '../data/TrendLine.tsx';
import { useShown } from '../lib/shown.ts';
import { nothing } from './bookParts.tsx';

type Beside = Pick<TrendLineProps, 'side' | 'signs'>;
/** The last 20 flights of Insights, from data that was worked out once. The tests of the two scenes that draw it hold it to the page. In `label` a # stands for the count. */
export interface Last20Data {
  words: { many: string; one: string; depth: string; band: string };
  chart: Omit<TrendLineProps, 'label' | 'points' | 'value' | 'press' | 'onPick'>;
  label: string;
  points: TrendPoint[]; all: Beside; few: Beside;
}

export function Last20Part({ words, chart, label, points, all, few: ten }: Last20Data) {
  const newest = points.at(-1)!, [value, setValue] = useState(newest.id), [place, { shown, few, line }] = useShown(points);
  return (
    <div className="wl-page-logbook__wide">
      <section className="wl-page-insights__section" aria-labelledby="last-20" ref={place}>
        <div className="wl-page-insights__head">
          <h2 className="wl-page-logbook__title" id="last-20">{line && shown.length > 1 ? words.many.replace('#', `${shown.length}`) : words.one}</h2>
          <Button kind="link" press="ins.20.depth" onPress={nothing}>{words.depth}</Button>
          <p className="wl-page-insights__sub">{words.band}</p>
        </div>
        <div data-v="ins.20"><div data-v="ins.20.said">{line ? <TrendLine {...chart} {...(few ? ten : all)} label={(shown) => label.replace('#', `${shown}`)} points={points} value={value} press="ins.20.pick" onPick={setValue} onOpen={nothing} /> : <p>{newest.said}</p>}</div></div>
      </section>
    </div>
  );
}
