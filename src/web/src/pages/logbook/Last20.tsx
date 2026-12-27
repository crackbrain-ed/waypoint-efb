// The last 20 landings on top of the flights, ten where the chart has less room: the chosen one says its figures under the chart.
import { hasPage } from '../../stage/insights/answers.ts';
import { chart, last20, newestLanded, words } from '../../stage/insights/last20.ts';
import { chosenOf } from '../../stage/logbook.ts';
import { Button } from '../../ui/base/Button.tsx';
import { TrendLine } from '../../ui/data/TrendLine.tsx';
import { useShown } from '../../ui/lib/shown.ts';
import type { TabProps } from './tab.ts';
import { useKept } from './useKept.ts';

export function Last20({ view, down }: Pick<TabProps, 'view' | 'down'>) {
  const last = last20(view), [picked, pick] = useKept<string | null>('last20', null), [place, { shown, few, line }] = useShown(last?.points ?? []);
  if (!last) return null;
  // The flight that was chosen may be none of those that are shown any more.
  const chosen = shown.find((p) => p.id === picked) ?? newestLanded(shown), { lead, say } = chosenOf(view, chosen.id);
  return (
    <section className="wl-page-insights__section" aria-labelledby="last-20" ref={place}>
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id="last-20">{words.title(line ? shown.length : 1)}</h2>
        {hasPage(view, 'stable') && <Button kind="link" press="ins.20.depth" onPress={() => down({ tab: 'home', q: 'stable' })}>{words.depth}</Button>}
      </div>
      <div data-v="log.trend"><div data-v="ins.20"><div data-v="ins.20.said">
        {line ? <TrendLine {...chart} {...(few ? last.few : last.all)} points={last.points} value={chosen.id} press="log.pick" onPick={pick} onOpen={(flight) => down({ tab: 'logbook', flight })} open={{ text: words.open, press: 'log.landing' }} /> : <p>{chosen.said}</p>}
      </div></div></div>
      {line && <p><span data-v="log.lead">{lead}</span>{say && <> <span data-v="log.say">{say}</span></>}</p>}
      <p>{words.band}</p>
    </section>
  );
}
