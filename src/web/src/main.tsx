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
import { App } from './App.tsx';
import { tellFields } from './finger.ts';
import { watchFrames } from './putAway.ts';
import { startPicture } from './startPicture.ts';

if (__TABLET__) {
  watchFrames(window);
  tellFields(window);
}

// The tablet's version has no start picture.
const endStart = __TABLET__ ? undefined : startPicture(window);
createRoot(document.getElementById('root')!).render(<App onDrawn={endStart} />);
