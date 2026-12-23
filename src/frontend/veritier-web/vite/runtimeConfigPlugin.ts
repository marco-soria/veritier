import type { Plugin } from 'vite';
import { parseRuntimeConfig, type RuntimeConfig } from '../src/runtimeConfig.ts';

const names = ['ENTRA_CLIENT_ID', 'ENTRA_AUTHORITY', 'ENTRA_API_SCOPE'] as const;

type Environment = Record<string, string | undefined>;

/** All three variables give Entra and none gives development sign-in. Errors name the variables, never the values. */
export function runtimeConfigFrom(environment: Environment): RuntimeConfig {
  const [clientId, authority, apiScope] = names.map((name) => environment[name]);
  if (!clientId && !authority && !apiScope) {
    return { auth: { mode: 'dev' } };
  }

  const missing = names.filter((name) => !environment[name]);
  if (missing.length > 0) {
    throw new Error(`Set all of ${names.join(', ')} or none of them. Missing: ${missing.join(', ')}.`);
  }

  const config = parseRuntimeConfig({ auth: { mode: 'entra', clientId, authority, apiScope } }, false);
  if (!config) {
    throw new Error(`One of ${names.join(', ')} has an invalid format.`);
  }

  return config;
}

/** Serves /runtime-config.json in development. In the container the entry script writes the same shape. */
export function runtimeConfigPlugin(environment: Environment): Plugin {
  return {
    name: 'veritier-runtime-config',
    apply: 'serve',
    configureServer(server) {
      const body = JSON.stringify(runtimeConfigFrom(environment));
      server.middlewares.use('/runtime-config.json', (_request, response) => {
        response.setHeader('Content-Type', 'application/json');
        response.setHeader('Cache-Control', 'no-store');
        response.end(body);
      });
    },
  };
}
