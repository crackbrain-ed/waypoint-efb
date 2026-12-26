// The switch between the new pages and the old ones, from this window's address alone: ?look=old, and ?motion=still for the new ones without
// movement. Nothing is kept, nothing in the page leads there, and nothing of the address goes anywhere: only these exact words are known.

const holds = (search: string, name: string, value: string): boolean => {
  const said = search.replace(/^\?/, '').split('&').filter((part) => part.split('=')[0] === name);
  return said.length === 1 && said[0] === `${name}=${value}`;
};

export interface Look { still: boolean }
/** Null: the old pages. */
export const lookFrom = (search: string): Look | null => (holds(search, 'look', 'old') ? null : { still: holds(search, 'motion', 'still') });
