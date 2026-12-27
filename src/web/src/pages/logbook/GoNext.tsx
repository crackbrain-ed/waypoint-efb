// Before the next flight: what the pilot's flights say of it. Without one, up to three to think about, each with the way to Fly.
import { goOf, words } from '../../stage/insights/go.ts';
import { Button } from '../../ui/base/Button.tsx';
import type { TabProps } from './tab.ts';
import { useNames } from './useNames.ts';
import { Ways } from './Ways.tsx';

export default function GoNext({ view, plan }: TabProps) {
  const go = goOf(view, useNames());
  if (!go) return null;
  return (
    <section className="wl-page-insights__section" aria-labelledby="go">
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id="go">{go.title}</h2>
        <p className="wl-page-insights__sub" data-v="ins.go.sub"><Ways text={go.sub} ways={go.kind === 'before' ? go.ways : undefined} /></p>
      </div>
      {go.kind === 'before' ? (
        <>
          {go.lines.length > 0 && (
            <dl className="wl-page-insights-go" data-v="ins.go.before">
              {go.lines.map(({ id, name, says, ways, more }) => <div className="wl-page-insights-go__line" key={id}><dt className="wl-page-insights-go__name">{name}</dt><dd><b><Ways text={says} ways={ways} /></b>{more && <span className="wl-page-logbook__quiet"> {more}</span>}</dd></div>)}
            </dl>
          )}
          {go.note && <p className="wl-page-logbook__quiet" data-v="ins.go.waits">{go.note}</p>}
        </>
      ) : go.ideas.length > 0 ? (
        <ul className="wl-page-insights-go" data-v="ins.go.next">
          {go.ideas.map(({ from, to, route, why, when, press }) => (
            <li className="wl-page-insights-go__idea" key={to}>
              <b>{route}</b><span>{why} <span className="wl-page-logbook__quiet">{when}</span></span>
              {plan && <Button kind="quiet" press="ins.go.plan" name={press} onPress={() => plan(from, to)}>{words.plan}</Button>}
            </li>
          ))}
        </ul>
      ) : go.none && <p>{go.none}</p>}
    </section>
  );
}
