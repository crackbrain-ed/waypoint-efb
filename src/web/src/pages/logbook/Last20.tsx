// Your last 20 flights, ten where the chart has less room: the chosen one says its figures under the chart, and opens its debrief.
import { isAnswered } from '../../stage/insights/answers.ts';
import { chart, last20, words } from '../../stage/insights/last20.ts';
import { Button } from '../../ui/base/Button.tsx';
import { TrendLine } from '../../ui/data/TrendLine.tsx';
import { useShown } from '../../ui/lib/shown.ts';
import type { TabProps } from './tab.ts';
import { useKept } from './useKept.ts';

export default function Last20({ view, open, down }: TabProps) {
  const last = last20(view), [picked, pick] = useKept<string | null>('last20', null), [place, { shown, few, line }] = useShown(last?.points ?? []);
  if (!last) return null;
  // The flight that was chosen may be none of those that are shown any more.
  const newest = last.points.at(-1)!, chosen = shown.find((p) => p.id === picked) ?? newest;
  return (
    <section className="wl-page-insights__section" aria-labelledby="last-20" ref={place}>
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id="last-20">{words.title(line ? shown.length : 1)}</h2>
        {isAnswered(view, 'stable') && <Button kind="link" press="ins.20.depth" onPress={() => down({ tab: 'home', q: 'stable' })}>{words.depth}</Button>}
        <p className="wl-page-insights__sub">{words.band}</p>
      </div>
      <div data-v="ins.20"><div data-v="ins.20.said">{line ? <TrendLine {...chart} {...(few ? last.few : last.all)} points={last.points} value={chosen.id} press="ins.20.pick" onPick={pick} onOpen={open} /> : <p>{newest.said}</p>}</div></div>
    </section>
  );
}
