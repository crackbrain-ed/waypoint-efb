import { createElement } from 'react';
import { Drawing } from '../base/Icon.tsx';

/** A small sign inside a drawing: it needs its place and its size as attributes. */
export const signAt = (name: string, x: number, y: number) => createElement('svg', { className: 'wl-icon wl-icon--s', x, y, width: 18, height: 18, viewBox: '0 0 24 24', 'aria-hidden': true },
  createElement(Drawing, { prefix: 'wl-i-', name, known: window.wlIcons }));
