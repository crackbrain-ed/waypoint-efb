import { Icon } from '../base/Icon.tsx';
import { Tag } from '../base/Tag.tsx';

export interface AnswerListProps<Id extends string> {
  rows: readonly {
    id: Id;
    question: string;
    answer: string;
    /** A word after the answer. */
    tag?: string;
    /** It has a page. Without one the answer says what it waits for, or why it can't be told. */
    opens: boolean;
  }[];
  press: string;
  onOpen: (id: Id) => void;
}

/** Questions with their answers, one per row. */
export function AnswerList<Id extends string>({ rows, press, onOpen }: AnswerListProps<Id>) {
  return (
    <ul className="wl-answer-list">
      {rows.map(({ id, question, answer, tag, opens }) => {
        const words = <span className="wl-answer-list__words"><span className="wl-answer-list__question">{question}</span>{' '}<span className="wl-answer-list__answer">{answer}</span>{tag && <>{' '}<Tag>{tag}</Tag></>}</span>;
        return (
          <li key={id}>
            {opens ? <button type="button" className="wl-answer-list__row wl-answer-list__row--opens" data-press={press} onClick={() => onOpen(id)}>{words}<Icon name="chevron-right" size={18} /></button>
              : <div className="wl-answer-list__row">{words}</div>}
          </li>
        );
      })}
    </ul>
  );
}
