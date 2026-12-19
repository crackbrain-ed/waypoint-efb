import { createRoot } from 'react-dom/client';
import '../../../design-system/tokens.css';
import '../../../design-system/components.css';
import '../../../design-system/icons.js';
import '../../../design-system/skylines.js';
import './app.css';
import './layout.css';
import './fly.css';
import { App } from './App.tsx';

createRoot(document.getElementById('root')!).render(<App />);
