import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights.json';
import { AnswersPart, type AnswersData } from '../answersPart.tsx';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';

/** "Your flights answer" of Insights alone, in the column it has in the page, with the words of that scene. pages/logbook/homeScene.test.ts holds them to the page. */
const { frame } = book as unknown as { frame: BookFrame }, drawn = data as unknown as Record<string, { answers?: AnswersData }>;
const said = (view: string) => JSON.stringify(drawn[view].answers);

/** Those views of the page that answer otherwise than the ones before them. */
export const views = Object.keys(drawn).filter((v, i, all) => drawn[v].answers && all.findIndex((other) => said(other) === said(v)) === i), stillAlike = true;
/** Every view is measured at every size. The pictures of the whole one are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'last').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'last' }: { view?: string }) {
  return <BookPage frame={frame} tab="home"><div className="wl-page-logbook"><AnswersPart {...drawn[view].answers!} /></div></BookPage>;
}

/** Twelve questions; only one with an answer is a press; no word lies on another. */
export function check(): string[] {
  const wrong = [...checkBook(), ...apart()], rows = [...document.querySelectorAll('.wl-answer-list__row')];
  if (rows.length !== 12) wrong.push(`${rows.length} questions`);
  for (const row of rows) if (row.matches('button') !== Boolean(row.querySelector('svg'))) wrong.push(`"${row.textContent}" says something else than it does`);
  return wrong;
}
