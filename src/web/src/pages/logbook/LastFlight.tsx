// The last flight, on top of Insights. Its page is one press away.
import { lastFlight, lastWords } from '../../stage/insights/last.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Hero } from './Hero.tsx';
import type { TabProps } from './tab.ts';

export function LastFlight({ view, open, down, lost, flightPage, moments }: Pick<TabProps, 'view' | 'open' | 'down' | 'lost' | 'flightPage' | 'moments'>) {
  const last = lastFlight(view);
  return last && (
    <Hero id={last.id} of={(pressed) => lastFlight(view, pressed)} from={view.last?.id === last.id ? view.last : null} newest={`${last.id} ${view.waiting}`} head={last.head} wire="ins.last" headId="last-flight" down={down} lost={lost} flightPage={flightPage} moments={moments}>
      <div className="wl-page-insights__presses">
        <Button kind="quiet" press="ins.last.flight" onPress={() => down({ tab: 'logbook', flight: last.id })}>{lastWords.flight}</Button>
        <Button kind="quiet" press="ins.last.open" onPress={() => open(last.id)}>{lastWords.open}</Button>
      </div>
    </Hero>
  );
}
