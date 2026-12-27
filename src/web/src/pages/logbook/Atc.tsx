// What stands on the page of "How much of the way had ATC online?": a line for each flight, and the positions of the newest one.
import { atcDrawn, lanes, positions } from '../../stage/insights/atc.ts';
import { AtcLanes } from '../../ui/data/AtcLanes.tsx';
import { FigureTable } from '../../ui/data/FigureTable.tsx';
import type { AnswerProps } from './answerPart.ts';

export default function Atc({ page, view }: AnswerProps<'atc'>) {
  const { title, label, lanes: flights, last } = atcDrawn(page, view);
  return (
    <>
      <section className="wl-page-insights__section" aria-labelledby="atc">
        <h2 className="wl-page-logbook__title" id="atc">{title}</h2>
        <div data-v="ins.atc.flights"><AtcLanes {...lanes} label={label} lanes={flights} /></div>
      </section>
      {last && (
        <section className="wl-page-insights__section" aria-labelledby="atc-last">
          <h2 className="wl-page-logbook__title" id="atc-last">{last.title}</h2>
          <div data-v="ins.atc.positions">{last.none ? <p>{last.none}</p> : <FigureTable {...positions} rows={last.rows} />}</div>
        </section>
      )}
    </>
  );
}
