import { broadcastResponseToMainFrame } from '@azure/msal-browser/redirect-bridge';
import './styles.css';

broadcastResponseToMainFrame().catch(() => {
  // The error is not shown or logged: it can describe the sign-in response.
  document.getElementById('progress')?.setAttribute('hidden', '');
  document.getElementById('failure')?.removeAttribute('hidden');
});
