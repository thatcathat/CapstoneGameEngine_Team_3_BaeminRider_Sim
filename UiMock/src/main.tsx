import '@astryxdesign/core/reset.css';
import '@astryxdesign/core/astryx.css';
// Hangul for the rider theme's Pretendard (OFL-1.1): the Fontsource copy the theme loads has Latin only.
import 'pretendard/dist/web/static/pretendard-dynamic-subset.css';
import {StrictMode} from 'react';
import {createRoot} from 'react-dom/client';
import App from './App';

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
