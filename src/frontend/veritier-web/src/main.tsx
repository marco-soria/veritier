import { StrictMode, type ReactNode } from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter } from 'react-router';
import { App } from './App.tsx';
import { loadRuntimeConfig } from './runtimeConfig.ts';
import './styles.css';

async function start(): Promise<ReactNode> {
  const config = await loadRuntimeConfig();
  if (config?.auth.mode === 'entra') {
    const { MsalSession, startMsal } = await import('./auth/msalSession.tsx');
    const session = await startMsal(config.auth);
    return (
      <MsalSession {...session}>
        <App />
      </MsalSession>
    );
  }

  // The build removes this branch, and with it the development sign-in (ADR-0007).
  if (import.meta.env.DEV && config) {
    const { DevelopmentSession } = await import('./auth/developmentSession.tsx');
    return (
      <DevelopmentSession>
        <App />
      </DevelopmentSession>
    );
  }

  throw new Error('No usable runtime config.');
}

// The Back button can bring back a page from memory that still shows a session that has ended.
window.addEventListener('pageshow', (event) => {
  if (event.persisted) {
    window.location.reload();
  }
});

const container = document.getElementById('root');
if (container) {
  const root = createRoot(container);
  start().then(
    (app) => {
      root.render(
        <StrictMode>
          <BrowserRouter>{app}</BrowserRouter>
        </StrictMode>,
      );
    },
    () => {
      root.render(
        <main>
          <h1>VeriTier cannot start</h1>
          <p role="alert">The sign-in configuration is missing or not valid. Try again later.</p>
        </main>,
      );
    },
  );
}
