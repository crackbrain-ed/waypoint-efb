import { createRoot } from 'react-dom/client';
import '../../../design-system/tokens.css';
import '../../../design-system/components.css';
import '../../../design-system/icons.js';
import '../../../design-system/skylines.js';
import './app.css';
import './layout.css';
import './fly.css';
import '../../../design-system/flight.css';
import '../../../design-system/insights.css';
import '../../../design-system/line/icons.js';
import '../../../design-system/line/line.css';
import { App } from './App.tsx';
import { tellFields } from './finger.ts';
import { lookFrom } from './lookSwitch.ts';
import { watchFrames } from './putAway.ts';
import { startPicture } from './startPicture.ts';
import { followTheme, setTheme } from './ui/base/theme.ts';
import { read, subscribe } from './wire/keep.ts';

if (__TABLET__) {
  watchFrames(window);
  tellFields(window);
}

const line = lookFrom(location.search);
// The styles of the new pages say on the root whether the browser's own parts are dark or light. The pages of today follow Windows alone.
if (line) followTheme(document.documentElement, () => read('theme'), subscribe);
else setTheme(document.documentElement, null);
// The tablet's version has no start picture.
const endStart = __TABLET__ ? undefined : startPicture(window);
createRoot(document.getElementById('root')!).render(<App onDrawn={endStart} line={line} />);
