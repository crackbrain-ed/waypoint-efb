// The last flight: its landing and what the core says of it, its score, its height over the plan, and two notes.
import { lastFlight, lastWords, type Small } from '../../stage/insights/last.ts';
import { Button } from '../../ui/base/Button.tsx';
import { LeadValue } from '../../ui/base/LeadValue.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { ProfileChart } from '../../ui/data/ProfileChart.tsx';
import { ScoreBar } from '../../ui/data/ScoreBar.tsx';
import { skylineOf } from '../../ui/lib/skyline.ts';
import type { TabProps } from './tab.ts';

const drawing = (code: string | null) => (code === null ? null : skylineOf(code).replace('sky-', ''));
const Figures = ({ small }: { small: Small[] }) => <ul className="wl-page-insights__small">{small.map(({ id, ...f }) => <li key={id}><Value wire="ins.last.answers" {...f} state={f.sign ? 'sign' : 'ok'} /></li>)}</ul>;

export function LastFlight({ view, open }: Pick<TabProps, 'view' | 'open'>) {
  const last = lastFlight(view);
  if (!last) return null;
  const { lead, say, small, score, profile, noProfile, notes, ends } = last;
  return (
    <section className="wl-page-logbook__all wl-page-insights__last" aria-labelledby="last-flight">
      <div className="wl-page-insights__landing">
        <h2 className="wl-page-logbook__quiet" id="last-flight" data-v="ins.last.head">{last.head}</h2>
        <LeadValue wire="ins.g" figure={lead.figure} unit={lead.unit} state={lead.sign ? 'sign' : 'ok'} sign={lead.sign} />
        {say && <div data-v="ins.last.say"><Sentence>{say}</Sentence></div>}
        {small.length > 0 && <Figures small={small} />}
      </div>
      {score && <div className="wl-page-insights__score" data-v="ins.last.ring"><div data-v="ins.last.parts"><ScoreBar {...score} /></div></div>}
      <div className="wl-page-insights__wide" data-v="ins.last.profile">{profile ? <ProfileChart {...profile} cities={{ from: drawing(ends.from), to: drawing(ends.to) }} /> : <p>{noProfile}</p>}</div>
      <div className="wl-page-insights__wide wl-page-insights__foot">
        {notes.length > 0 && <div className="wl-page-insights__notes" data-v="ins.last.notes">{notes.map((n) => <p key={n.kind}><b>{n.name}</b> {n.text}</p>)}</div>}
        <Button kind="quiet" press="ins.last.open" onPress={() => open(last.id)}>{lastWords.open}</Button>
      </div>
    </section>
  );
}
