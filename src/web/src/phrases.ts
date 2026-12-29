// The short texts that several places say word for word. Each stands here once; a text that one place says stays there.
import type { ListsAt } from './state.ts';

export const TRY_AGAIN = 'Try again';
export const LOOK_FOR = 'Look for the booking';
export const READ_AGAIN = 'Read again';
export const UNREAD_STATE = 'Not read';
export const UNANSWERED = "wayPoint isn't answering.";
/** Why nothing of the flights was read, when it is the file itself. */
export const FILE_UNREAD = "wayPoint can't read your flights file.";
/** What was not read, with its reason; when the file is the reason, that alone says it. */
export const unreadSay = (what: string, why: string) => (why === FILE_UNREAD ? { says: why } : { says: what, why });
/** After a press that did not reach wayPoint. */
export const UNCHANGED = "wayPoint isn't answering. Nothing was changed.";
/** Why the airline's site was not read, by how the reading ended. */
export const SITE_UNREAD: Partial<Record<ListsAt, string>> = {
  noAnswer: "{airline} didn't answer.", noWindow: "wayPoint can't open its own window on this PC.", unreadable: "wayPoint doesn't know this page of {airline}.",
};
