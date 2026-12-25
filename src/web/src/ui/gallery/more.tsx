/** "More" as every page has it while nothing waits there, or with the count of what waits: the words of the bar's place, and the button in the head. */
export const moreInBar = { text: 'More', press: 'more.open', onPress: () => {} };
export const moreWith = (count?: { n: number; words: string } | null) => (
  <button type="button" className="wl-button wl-button--quiet" data-press="more.open" aria-haspopup="dialog" aria-expanded={false}>More{count && <>{' '}<span className="wl-page-around__count">{count.n}<span className="wl-said"> {count.words}</span></span></>}</button>
);
export const moreInHead = moreWith();
