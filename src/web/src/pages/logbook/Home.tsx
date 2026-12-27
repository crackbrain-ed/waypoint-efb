// Insights: the last flight, then the sections that have a file in homeParts/, then how it all is measured.
import { useCallback, useEffect, useState } from 'react';
import { howHome } from '../../stage/insights/last.ts';
import { missing } from '../around/NoPage.tsx';
import { FirstPage } from './FirstPage.tsx';
import { homeFor, homeOrder, type HomeEntry } from './homePart.ts';
import { LastFlight } from './LastFlight.tsx';
import { Measured } from './Measured.tsx';
import type { TabProps } from './tab.ts';
import { usePart } from './usePart.ts';

type Without = 'failed' | 'late' | null;

function Section({ entry, wide, props, onWithout }: { entry: HomeEntry; wide: boolean | 'all'; props: TabProps; onWithout: (id: HomeEntry['id'], why: Without) => void }) {
  const { Part, why } = usePart(entry);
  useEffect(() => onWithout(entry.id, why), [entry.id, why, onWithout]);
  return <div className={wide === 'all' ? 'wl-page-logbook__all' : wide ? 'wl-page-logbook__wide' : 'wl-page-logbook__narrow'}>{Part && <Part {...props} />}</div>;
}

export default function Home(props: TabProps) {
  const { view, open, down } = props, [without, setWithout] = useState<Partial<Record<HomeEntry['id'], Without>>>({});
  const onWithout = useCallback((id: HomeEntry['id'], why: Without) => setWithout((all) => ((all[id] ?? null) === why ? all : { ...all, [id]: why })), []);
  const all = Object.values(without), why = all.find((w) => w === 'failed') ?? all.find((w) => w === 'late'), said = why && missing(why);
  if (view.flights === 0) return <FirstPage {...props} />;
  return (
    <>
      <div className="wl-page-logbook">
        <LastFlight view={view} open={open} down={down} />
        {homeOrder.map(({ id, ...room }) => { const entry = homeFor(id); return entry && (entry.shown?.(view) ?? true) && <Section entry={entry} {...room} props={props} onWithout={onWithout} key={id} />; })}
        {/* Once for all sections that did not come. */}
        {said && <div className="wl-page-logbook__group">{said.sentence}<div>{said.press}</div></div>}
      </div>
      <div data-v="ins.how"><div data-v="ins.g.how"><Measured {...howHome(view)} /></div></div>
    </>
  );
}
