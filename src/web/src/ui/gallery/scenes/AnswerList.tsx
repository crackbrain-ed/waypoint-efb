import { AnswerList, type AnswerListProps } from '../../data/AnswerList.tsx';

const ROWS: AnswerListProps<string>['rows'] = [
  { id: 'changed', question: 'How do I touch down?', answer: '1.23 G in the middle of your last 20.', tag: 'changed', opens: true },
  { id: 'long', question: 'How good is the plan?', answer: 'Air time within 5 min of the plan on 13 of 20 flights with the Example Aircraft of a Very Long Name and One More Word.', tag: 'changed', opens: true },
  { id: 'waits', question: 'Do I land differently at night?', answer: 'After 8 landings at night in the sim. 7 so far, counted from version 1.0.16.', opens: false },
  { id: 'unknown', question: 'Do I burn what the plan says?', answer: "Can't tell. The sim's fuel reading may not be your aircraft's own, so it is not used.", opens: false },
];
export const views = [''], stillAlike = true;

export default function Scene() {
  return <div style={{ maxWidth: 540, padding: 18 }}><AnswerList rows={ROWS} press="example" onOpen={() => {}} /></div>;
}

/** Nothing leaves its row, each is high enough for a finger, and only a row that opens has the sign for it. */
export function check(): string[] {
  const wrong: string[] = [];
  for (const row of document.querySelectorAll('.wl-answer-list__row')) {
    if (row.scrollWidth > row.clientWidth + 1) wrong.push(`"${row.textContent}" is wider than the list`);
    if (row.getBoundingClientRect().height < 44) wrong.push(`"${row.textContent}" is too low`);
    if (row.matches('button') !== Boolean(row.querySelector('svg'))) wrong.push(`"${row.textContent}" says something else than it does`);
  }
  return wrong;
}
