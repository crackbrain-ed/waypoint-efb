// Insights before the first flight: one thing to do, what will stand here, and what can be brought in. With an import its hours come first.
import { firstPage, importedSay } from '../../stage/insights/last.ts';
import { leftOut, words } from '../../stage/logbook.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { History } from './History.tsx';
import { Imported } from './Imported.tsx';
import type { TabProps } from './tab.ts';

export function FirstPage(props: TabProps) {
  const { view, start } = props, { imported } = view, left = leftOut(view), begin = <div><Button press="log.start" onPress={start}>{words.none}</Button></div>;
  const unread = left && <p data-v="log.left">{left}</p>;
  if (imported) return <>{unread}<div data-v="ins.imported"><Sentence>{importedSay(imported)}</Sentence></div><Imported view={view} /><History {...props} />{begin}</>;
  const { scores, coming } = firstPage;
  return (
    <>
      {unread}
      <div className="wl-page-logbook__group" data-v="ins.first"><Sentence>{words.first}</Sentence>{begin}</div>
      <div className="wl-page-logbook">
        <section className="wl-page-logbook__wide wl-page-insights__section" aria-labelledby="first-scores">
          <h2 className="wl-page-logbook__title" id="first-scores">{scores.title}</h2>
          <p className="wl-page-insights__empty">{scores.none}</p>
        </section>
        <section className="wl-page-logbook__narrow wl-page-insights__section" aria-labelledby="first-coming">
          <h2 className="wl-page-logbook__title" id="first-coming">{coming.title}</h2>
          <ul>{coming.rows.map((r) => <li className="wl-page-insights__coming" data-when key={r.name}><span className="wl-page-logbook__quiet">{r.when}</span><b>{r.name}</b></li>)}</ul>
        </section>
      </div>
      <History {...props} />
    </>
  );
}
