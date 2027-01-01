// The short texts that several places say word for word. Each stands here once; a text that one place says stays there.
import type { ListsAt } from './state.ts';

export const TRY_AGAIN = 'Try again';
export const LOOK_FOR = 'Look for the booking';
export const READ_AGAIN = 'Read again';
export const UNREAD_STATE = 'Not read';
export const UNANSWERED = "wayPoint isn't answering.";
/** Why nothing of the flights was read, when it is the file itself. */
export const FILE_UNREAD = "Your flights file was not read.";
/** What was not read, with its reason; when the file is the reason, that alone says it. */
export const unreadSay = (what: string, why: string) => (why === FILE_UNREAD ? { says: why } : { says: what, why });
/** How the figures of a touchdown are read. */
export const TOUCH_METHOD = "Rate, pitch and bank are the sim's values at main wheel contact. G is the highest reading from just before contact to 2 seconds after it.";
/** After a press that did not reach wayPoint. */
export const UNCHANGED = "wayPoint isn't answering. Nothing was changed.";
/** Why the airline's site was not read, by how the reading ended. */
export const SITE_UNREAD: Partial<Record<ListsAt, string>> = {
  noticesFirst: "wayPoint doesn't know this page of {airline}.",
  noAnswer: "{airline} didn't answer.", noWindow: "wayPoint can't open its own window on this PC.", unreadable: "wayPoint doesn't know this page of {airline}.",
};
/** What the airline's site wants read before it goes on. `n`: absent when not known. */
export const noticesCount = (n?: number | null): string => (!n ? 'NOTAMs' : n === 1 ? '1 NOTAM' : `${n} NOTAMs`);
export const noticesFirst = (n?: number | null, site = '{airline}'): string => `${site} has ${noticesCount(n)} you must read first.`;
export const readThere = (n?: number | null): string => (n === 1 ? 'Read it there' : 'Read them there');
export const OPEN_NOTICES = 'Open the NOTAMs';
/** The status of the plan beside the label "Plan", which already says of what. */
export const bareStatus = (line: string) => line.replace(/^Plan (\w)/, (_, first: string) => first.toUpperCase());
