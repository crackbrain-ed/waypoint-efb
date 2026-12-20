/** A value that is not there, where there is no room for words: the cause is its title, and what is read out. */
export const Dash = ({ why }: { why: string }) => (
  <span title={why}><span aria-hidden="true">–</span><span className="wp-visually-hidden">{why}</span></span>
);
