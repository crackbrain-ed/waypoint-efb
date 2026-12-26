import { createRoot } from 'react-dom/client';
import '../../../design-system/skylines.js';
import '../../../design-system/line/icons.js';
import '../../../design-system/line/line.css';
import { App } from './App.tsx';
import { tellFields } from './finger.ts';
import { stillFrom } from './look.ts';
import { watchFrames } from './putAway.ts';
import { startPicture } from './startPicture.ts';
import { followTheme } from './ui/base/theme.ts';
import { read, subscribe } from './wire/keep.ts';

if (__TABLET__) {
  watchFrames(window);
  tellFields(window);
}

// The styles say on the root whether the browser's own parts are dark or light.
followTheme(document.documentElement, () => read('theme'), subscribe);
// The tablet's version has no start picture.
const endStart = __TABLET__ ? undefined : startPicture(window);
createRoot(document.getElementById('root')!).render(<App onDrawn={endStart} still={stillFrom(location.search)} />);
