// The tablet's browser lays out what stands in a button as blocks when the button is a grid: only from r265851 (2020) does
// WebKit draw it as a grid (bug 209656). So its version puts the content into one element that takes the button's layout over.
import { Fragment, jsx as drawn, jsxs as drawnAll } from 'react/jsx-runtime';

export const INNER = 'wl-in';

const within = (draw) => (type, props, key) => {
  const { children } = props;
  if (type !== 'button' || children === undefined || children === null || typeof children === 'boolean') return draw(type, props, key);
  return drawn(type, Object.assign({}, props, { children: draw(INNER, { children }) }), key);
};
export const jsx = within(drawn), jsxs = within(drawnAll);
export { Fragment };
