// The short texts that several places say word for word. Each stands here once; a text that one place says stays there.
import type { ListsAt } from './state.ts';

export const TRY_AGAIN = 'Try again';
export const READ_AGAIN = 'Read again';
export const UNREAD_STATE = 'Not read';
export const UNANSWERED = "wayPoint isn't answering.";
/** After a press that did not reach wayPoint. */
export const UNCHANGED = "wayPoint isn't answering. Nothing was changed.";
/** Why the airline's site was not read, by how the reading ended. */
export const SITE_UNREAD: Partial<Record<ListsAt, string>> = {
  noAnswer: '{airline} did not answer.', noWindow: "wayPoint can't open its window on this PC.", unreadable: "wayPoint doesn't know this page of {airline}.",
};
