export interface EntraConfig {
  mode: 'entra';
  clientId: string;
  authority: string;
  apiScope: string;
}

export interface RuntimeConfig {
  auth: EntraConfig | { mode: 'dev' };
}

// The container's entry script (docker/40-veritier-config.sh) checks the same three patterns.
const clientIdPattern = /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;
const authorityPattern = /^https:\/\/[a-z0-9-]+\.ciamlogin\.com\/[a-z0-9.-]+$/i;
const apiScopePattern = /^api:\/\/[a-z0-9.-]+\/[a-z0-9._-]+$/i;

const isObject = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null;
const matches = (value: unknown, pattern: RegExp): value is string => typeof value === 'string' && pattern.test(value);

/** Null when the value is not a usable config. The caller shows a fixed message, never the value. */
export function parseRuntimeConfig(value: unknown, allowDevelopment: boolean): RuntimeConfig | null {
  if (!isObject(value) || !isObject(value.auth)) {
    return null;
  }

  const { mode, clientId, authority, apiScope } = value.auth;
  if (mode === 'dev') {
    return allowDevelopment ? { auth: { mode } } : null;
  }

  return mode === 'entra' &&
    matches(clientId, clientIdPattern) &&
    matches(authority, authorityPattern) &&
    matches(apiScope, apiScopePattern)
    ? { auth: { mode, clientId, authority, apiScope } }
    : null;
}

export async function loadRuntimeConfig(): Promise<RuntimeConfig | null> {
  try {
    const response = await fetch('/runtime-config.json', { cache: 'no-store' });
    return response.ok ? parseRuntimeConfig(await response.json(), import.meta.env.DEV) : null;
  } catch {
    return null;
  }
}
