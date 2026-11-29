# Workspace access and evaluation walkthrough

Origin Vault has one shared internal workspace. Accounts are local to the installation; there is no self-registration. A reader is an internal teammate, **not** an anonymous buyer. Do not put documents for unrelated customers in the same installation. The public buyer passport is a separate preview built from committed synthetic data; it does not expose an uploaded file, rendered page, account or search result.

| Capability | Anonymous | Reader | Administrator |
|---|---|---|---|
| Open a public synthetic passport link | Yes | Yes | Yes |
| Consult workspace views, a known receipt, its result and index status | No | Yes | Yes |
| Search the shared document index, including POST queries | No | Yes | Yes |
| Upload or send a document for OCR; use review editing controls | No | No | Yes |
| Resume, save or clear one's own administrator work pointer | No | No | Yes |
| List/create users, edit roles, reset passwords, deactivate/reactivate | No | No | Yes |

## Public fixture accounts

The [standalone local demo](../README.md#try-the-local-demo-without-an-env) sets both initial
passwords in Compose for a new, loopback-only synthetic workspace. No private environment is
needed. These public defaults do not apply to the base or full SPUR stacks.

## Seed the local demo

In your private root `.env`, set `Auth__DemoSeedEnabled=true`, then set
`Auth__DemoAdminPassword` and `Auth__DemoReaderPassword` to different private passwords
(12–128 characters). Start or recreate the API with your usual Docker Compose command.
Demo mode replaces the normal first-admin bootstrap; the settings are not exposed to the browser.

After migrations the API creates only missing accounts: **demo.admin** (administrator)
and **demo.lector** (reader). An existing account with the same normalized name and role
is left untouched, even if disabled. A role collision or invalid password for a missing
account aborts startup without partially creating accounts. No demo accounts are
created by default; do not enable this mode on a production installation.

After first login, use **Users → Edit → New password** for password changes. The database
is authoritative: restarting with the old seed password does not reset the account.
Initial passwords for accounts already present can be cleared from the private environment
when recreating the API. Disabling the seed does not delete or deactivate existing users.
If you intentionally change a reserved account's role, disable the seed before restarting.

## One-click demo sign-in

A public demo can show a **Sign in as demo admin** button. Build the web image with
`VITE_DEMO_ADMIN_PASSWORD` set to the same value as `Auth__DemoAdminPassword` (on Railway, add it
as a variable of the web service and redeploy). The button is absent when the variable is empty,
which is the default.

This publishes the administrator password: it is readable in the site's JavaScript, and every
visitor can upload documents for OCR, read everything in the workspace and manage users, including
changing the demo password. Use it only on a separate demo workspace with invented or published
sample data, a password used nowhere else and a provider key with a limit you accept. Remove the
variable, redeploy and change the password when the demo period ends.

## Set up the first administrator

1. In the private root Compose environment, set `Auth__BootstrapUsername` and `Auth__BootstrapPassword` alongside the database password. Choose a unique password of 12–128 characters and a username of 3–64 ASCII letters/digits, dots, hyphens or underscores, starting with a letter/digit. Do not use an example password, pass credentials in a URL or put either value in a `VITE_*` variable.
2. Start the [local API and UI](../README.md#run-locally). Sign in to the workspace. The initial administrator is created only when the user table is empty. Restarting is not a password-reset method. After verifying first login, remove the bootstrap settings and recreate **only the API** at your next controlled restart; retain the database volume. Never delete a volume to recover an account.
3. Open **Users** to create named accounts. Use **Reader** for reviewers who do not maintain the workspace. Keep a second authorized administrator for recovery. Deactivate accounts instead of deleting them. Users cannot deactivate or demote themselves; at least one active administrator must remain.

## Show it to an evaluator

- Open a private browser window at `/#/documents`: the sign-in screen appears before workspace data. Sign in as an administrator, open **Users**, create a reader, edit its display name and reload to verify persistence.
- On first sign-in, the requested authorized address remains open without a tutorial. Use **Start the guided tour** in the toolbar only when you want help. Escape or **Skip tour** returns to the starting address without adding help steps to browser history.
- Sign out and enter as the reader. Navigate to the same receipt or Search; there is no upload control. Opening `/#/users` directly does not grant access, and the API refuses user management even without the UI.
- Keep the reader window open. From a separate administrator session, reset the reader's password or deactivate the account. The previous cookie no longer authorizes requests. Reactivating does not restore the old session.
- Open `/#/p/EX-100?share=0&lots=0` in another private window. The synthetic buyer passport renders without signing in. It is not a link granting access to the internal workspace.

## API and operating limits

See the [OpenAPI contract](api/openapi.json). Sign in with a JSON body; clients retain the returned HttpOnly cookie and send it on subsequent same-origin calls. Every POST/PATCH, including login, logout, uploads and read-only POST searches, needs `X-Workspace-Request: 1`. Cross-origin credentialed requests are not supported. No raw session tokens or passwords belong in logs, browser storage, shell history or screenshots.

The [work continuation pointer](work-continuation.md) is independent of the browser and session
cookie: another administrator never sees it, and a reader or demoted administrator receives only a
read-only state. It does not grant access, preserve a stale target or authorize a review.

Sessions have a fixed eight-hour expiry. Logout revokes the current session; password, role and activation changes invalidate affected sessions. The server reads current account state rather than trusting browser-supplied roles. Authentication failures return 401, insufficient permissions or a missing request marker return 403, conflicts such as duplicate usernames return 409, and the per-origin login limit returns 429. Legacy receipt diagnostics that issue anonymous GETs will return 401; use the authenticated receipt view instead. The application does not offer public invitations, email recovery, SSO, MFA, customer isolation, or an audit console. Keep the demo on loopback; production hosting requires a separate TLS/proxy and access-control review.

**Repeatable evidence:** `python -B tests/integration/test_workspace_auth.py` exercises the actual HTTP API and PostgreSQL; `python -B tests/integration/test_workspace_ui.py` drives Chromium through login, account maintenance and reader navigation. Both provision private Compose projects with generated credentials and synthetic inputs. `python -B tests/integration/test_workspace_tour.py` uses disposable local demo accounts, an invented workbook and first-login browser contexts to exercise the exact citation and optional keyboard help.
