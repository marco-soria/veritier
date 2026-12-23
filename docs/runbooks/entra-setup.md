# Entra External ID setup

Every id here is a placeholder. Never write real ids in the repository, an issue or a chat.

## App registrations
**VeriTier API**
1. Expose an API: application id URI `api://<api client id>`, scope `access_as_user`.
2. Manifest: `requestedAccessTokenVersion` is `2`, so the token's audience is the client id.
3. App roles for users, spelled exactly `Analyst`, `Reviewer` and `Admin`.
4. Enterprise application, Properties: "Assignment required?" is **No**. A user without a role is a guest.
5. Assign roles under Enterprise application, Users and groups.

**VeriTier Web**
1. Authentication, platform "Single-page application", with exactly these URIs. The first two receive the sign-in
   response; the other two receive the user after sign-out.
   - `http://localhost:5173/redirect.html`
   - `https://veritier.marcosoria.dev/redirect.html`
   - `http://localhost:5173/`
   - `https://veritier.marcosoria.dev/`
2. API permissions: delegated `access_as_user` on VeriTier API, with admin consent.
3. Add the app to the sign-up and sign-in user flow. Collect no extra attributes.

## Local sign-in with Entra
Each command asks for its value, so nothing stays in the shell history.

```powershell
$appHost = "src/backend/VeriTier.AppHost/VeriTier.AppHost.csproj"
aspire secret set Entra:TenantId --apphost $appHost
aspire secret set Entra:TenantSubdomain --apphost $appHost
aspire secret set Entra:ApiClientId --apphost $appHost
aspire secret set Entra:WebClientId --apphost $appHost
```

Restart Aspire after a change. To go back to development sign-in:

```powershell
aspire secret delete Entra:TenantId --apphost $appHost
```

## Check the sign-in
Repeat this after each deploy that touches sign-in (VT-R-008).

| Account | Expected on `/` |
| --- | --- |
| Analyst, Reviewer and Admin accounts | That role |
| A new sign-up with no assignment | Guest: read-only access |
| Any account, after a page reload | Still signed in, no loop |
| Sign out, then the browser's Back button | Signed out |

## Symptoms
Do not weaken a check to make sign-in pass.

| Symptom | Likely cause |
| --- | --- |
| `redirect_uri_mismatch` or AADSTS50011 | A URI above is missing or differs in path or slash |
| 401 from `/api/v1/me` ("Your session is no longer valid") | Audience, or the api app does not issue v2 tokens |
| 403 from `/api/v1/me` ("Your account is not allowed") | `scp` or `oid` is missing from the token |
| Guest for an assigned account | The role is assigned on another app or account, or the token is older than the assignment |
