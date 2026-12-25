// Your rhythm: the flights of each of the last ten weeks, and this week in a sentence.
import { chart, rhythmOf, words } from '../../stage/insights/passport.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Bars } from '../../ui/data/Bars.tsx';
import type { TabProps } from './tab.ts';

export default function Rhythm({ view, onSub }: TabProps) {
  const { says, ...bars } = rhythmOf(view);
  return (
    <section className="wl-page-insights__section" aria-labelledby="rhythm">
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id="rhythm">{words.rhythm}</h2>
        <Button kind="link" press="ins.rhythm.evenings" onPress={() => onSub({ tab: 'evenings' })}>{words.evenings}</Button>
        <p className="wl-page-insights__sub">{says}</p>
      </div>
      <div data-v="ins.rhythm"><Bars {...chart} {...bars} /></div>
    </section>
  );
}
