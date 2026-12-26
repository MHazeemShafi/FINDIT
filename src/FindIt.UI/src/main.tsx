import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import './index.css';
import { FloatingSearchApp } from './components/FloatingSearchApp';
import { MainShellApp } from './components/MainShellApp';

const isFloating = window.location.hash === '#floating';
document.documentElement.classList.add(isFloating ? 'floating-mode' : 'main-mode');

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    {isFloating ? <FloatingSearchApp /> : <MainShellApp />}
  </StrictMode>
);
