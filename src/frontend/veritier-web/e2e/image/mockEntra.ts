import type { BrowserContext } from '@playwright/test';

export const syntheticName = 'Synthia Testperson';
export const syntheticEmail = 'synthia@example.test';

// The values that scripts/web-image-smoke.ps1 gives the container.
const tenant = '00000000-0000-4000-8000-0000000000e1';
const clientId = '00000000-0000-4000-8000-0000000000b1';
const apiScope = 'api://00000000-0000-4000-8000-0000000000a1/access_as_user';
const authority = `https://example.ciamlogin.com/${tenant}`;

const base64Url = (value: object) => Buffer.from(JSON.stringify(value)).toString('base64url');
const redirectTo = (url: string) => `<script>location.replace(${JSON.stringify(url)})</script>`;

/** Answers for Entra. Every other request that would leave the container under test is refused. */
export async function mockEntra(context: BrowserContext, origin: string) {
  const seen: { authorize?: URL; logout?: URL } = {};
  const clientInfo = base64Url({ uid: 'synthetic-user', utid: tenant });
  const headers = { 'access-control-allow-origin': '*', 'access-control-allow-headers': '*' };

  await context.route(
    (url) => url.origin !== origin,
    async (route) => {
      const url = new URL(route.request().url());
      const parameter = (name: string) => url.searchParams.get(name) ?? '';

      switch (url.href.startsWith(`${authority}/`) ? url.pathname.split('/').at(-1) : undefined) {
        case 'openid-configuration':
          return route.fulfill({
            headers,
            json: {
              issuer: `${authority}/v2.0`,
              authorization_endpoint: `${authority}/oauth2/v2.0/authorize`,
              token_endpoint: `${authority}/oauth2/v2.0/token`,
              end_session_endpoint: `${authority}/oauth2/v2.0/logout`,
              jwks_uri: `${authority}/discovery/v2.0/keys`,
            },
          });
        case 'authorize': {
          seen.authorize = url;
          const response = new URLSearchParams({
            code: 'synthetic-code',
            client_info: clientInfo,
            state: parameter('state'),
          });
          return route.fulfill({
            contentType: 'text/html',
            body: redirectTo(`${parameter('redirect_uri')}#${response.toString()}`),
          });
        }
        case 'token': {
          const now = Math.floor(Date.now() / 1000);
          const claims = {
            aud: clientId,
            iss: `${authority}/v2.0`,
            iat: now,
            nbf: now,
            exp: now + 3600,
            oid: 'synthetic-user',
            sub: 'synthetic-subject',
            tid: tenant,
            nonce: seen.authorize?.searchParams.get('nonce'),
            name: syntheticName,
            preferred_username: syntheticEmail,
            ver: '2.0',
          };
          return route.fulfill({
            headers,
            json: {
              token_type: 'Bearer',
              scope: `${apiScope} openid profile offline_access`,
              expires_in: 3600,
              access_token: 'synthetic-access-token',
              refresh_token: 'synthetic-refresh-token',
              id_token: `${base64Url({ alg: 'none', typ: 'JWT' })}.${base64Url(claims)}.synthetic`,
              client_info: clientInfo,
            },
          });
        }
        case 'logout':
          seen.logout = url;
          return route.fulfill({
            contentType: 'text/html',
            body: redirectTo(parameter('post_logout_redirect_uri')),
          });
        default:
          return route.abort();
      }
    },
  );

  return seen;
}
