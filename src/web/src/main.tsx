import { createRoot } from 'react-dom/client';
import '../../../design-system/tokens.css';
import '../../../design-system/components.css';
import '../../../design-system/icons.js';
import '../../../design-system/line/icons.js';
import '../../../design-system/skylines.js';
import './app.css';
import './layout.css';
import './fly.css';
import '../../../design-system/flight.css';
import '../../../design-system/insights.css';
import { App } from './App.tsx';
import { tellFields } from './finger.ts';
import { watchFrames } from './putAway.ts';

if (__TABLET__) {
  watchFrames(window);
  tellFields(window);
}

createRoot(document.getElementById('root')!).render(<App />);
