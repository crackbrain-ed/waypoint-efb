// Where do I start down? The last flights against the plan's point, the time flown level on the way down, and what goes with a late start.
import { chart, descentOf, labelOf, words } from '../../stage/insights/descent.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { TrendLine } from '../../ui/data/TrendLine.tsx';
import type { AnswerProps } from './answerPart.ts';
import { GoesWith, Habit } from './GoesWith.tsx';
import { useKept } from './useKept.ts';

export default function Descent({ view, page, down, choice }: AnswerProps<'descent'>) {
  const all = choice?.range === 'all', { title, points, level } = descentOf(page, view, all), [picked, pick] = useKept<string | null>('ans.down', null), newest = points.at(-1), open = (flight: string) => down({ tab: 'logbook', flight });
  if (!newest) return null;
  return (
    <>
      <section className="wl-page-insights__section" aria-labelledby="descent">
        <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="descent">{title}</h2></div>
        <div data-v="ans.down">
          {points.filter((p) => p.value !== null).length > 1
            ? <TrendLine {...chart} label={(shown) => labelOf(shown, all ? points.length : null)} points={points} value={picked ?? newest.id} press="ans.down.pick" onPick={pick} onOpen={open} open={{ text: words.open, press: 'ans.down.open' }} />
            : <><p>{newest.said}</p><Button kind="link" beside press="ans.down.open" onPress={() => open(newest.id)}>{words.open}</Button></>}
        </div>
      </section>
      <div className="wl-page-logbook">
        <div className="wl-page-logbook__wide"><GoesWith pair={page.stable} /></div>
        <div className="wl-page-logbook__narrow"><Habit view={view} of="descent" form={page.form} /></div>
        {level.length > 0 && (
          <div className="wl-page-logbook__all" data-v="ans.level">
            <ul className="wl-page-logbook__facts">{level.map(({ id, ...f }) => <li className="wl-page-logbook__fact" key={id}><Value wire="ans.level.figure" {...f} /></li>)}</ul>
            <p className="wl-page-insights__sub">{words.levelNote}</p>
          </div>
        )}
      </div>
    </>
  );
}
