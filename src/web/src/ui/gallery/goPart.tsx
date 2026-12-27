import { Button } from '../base/Button.tsx';
import { nothing, Numbers, type Way } from './bookParts.tsx';

/** Before the next flight, or where to fly, from data that was worked out once. The tests of the scenes that draw it hold it to the page. */
export type GoData = { title: string; sub: string } & (
  | { kind: 'before'; ways?: Way[]; lines: { id: string; name: string; says: string; ways?: Way[]; more?: string }[]; note: string | null }
  | { kind: 'next'; ideas: { to: string; route: string; why: string; when: string; press: string }[]; none: string | null; plan?: string });

export const GoPart = (go: GoData) => (
  <div className="wl-page-logbook__all">
    <section className="wl-page-insights__section" aria-labelledby="go">
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id="go">{go.title}</h2>
        <p className="wl-page-insights__sub" data-v="ins.go.sub"><Numbers text={go.sub} ways={go.kind === 'before' ? go.ways : undefined} /></p>
      </div>
      {go.kind === 'before' ? (
        <>
          {go.lines.length > 0 && <dl className="wl-page-insights-go" data-v="ins.go.before">{go.lines.map(({ id, name, says, ways, more }) => <div className="wl-page-insights-go__line" key={id}><dt className="wl-page-insights-go__name">{name}</dt><dd><b><Numbers text={says} ways={ways} /></b>{more && <span className="wl-page-logbook__quiet"> {more}</span>}</dd></div>)}</dl>}
          {go.note && <p className="wl-page-logbook__quiet" data-v="ins.go.waits">{go.note}</p>}
        </>
      ) : go.ideas.length > 0 ? (
        <ul className="wl-page-insights-go" data-v="ins.go.next">
          {go.ideas.map(({ to, route, why, when, press }) => (
            <li className="wl-page-insights-go__idea" key={to}>
              <b>{route}</b><span>{why} <span className="wl-page-logbook__quiet">{when}</span></span>
              {go.plan && <Button kind="quiet" press="ins.go.plan" name={press} onPress={nothing}>{go.plan}</Button>}
            </li>
          ))}
        </ul>
      ) : go.none && <p>{go.none}</p>}
    </section>
  </div>
);
