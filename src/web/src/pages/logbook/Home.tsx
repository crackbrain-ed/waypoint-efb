// Insights: the last flight, then the sections that have a file in homeParts/, then how it all is measured. Notes that are muted are still today's.
import { howHome } from '../../stage/insights/last.ts';
import { FirstPage } from './FirstPage.tsx';
import { homeFor, homeOrder, type HomeEntry } from './homePart.ts';
import { LastFlight } from './LastFlight.tsx';
import { Measured } from './Measured.tsx';
import type { TabProps } from './tab.ts';
import { usePart } from './usePart.ts';

function Section({ entry, wide, props }: { entry: HomeEntry; wide: boolean; props: TabProps }) {
  const Part = usePart(entry);
  return <div className={wide ? 'wl-page-logbook__wide' : 'wl-page-logbook__narrow'}>{Part && <Part {...props} />}</div>;
}

export default function Home({ rest, ...props }: TabProps) {
  const { view, open } = props;
  if (view.flights === 0) return <FirstPage {...props} />;
  const parts = <div className="wl-page-logbook"><LastFlight view={view} open={open} />{homeOrder.map(({ id, wide }) => { const entry = homeFor(id); return entry && <Section entry={entry} wide={wide} props={props} key={id} />; })}</div>;
  const how = <div data-v="ins.how"><div data-v="ins.g.how"><Measured {...howHome(view)} /></div></div>;
  if (!rest) return <>{parts}{how}</>;
  // Today's part has the styles of today, so the new ones stand around it.
  return <><div className="wl-root wl-page-logbook__both-new">{parts}</div>{rest}<div className="wl-root wl-page-logbook__both-new wl-page-logbook__both-end">{how}</div></>;
}
