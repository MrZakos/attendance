# Production

First deployed on 2026-12-05 with `aspire deploy` (owner decision "Fix, then deploy"). That deployment has since been taken down: on 2026-12-13 its address no longer resolved and the resource group `rg-attendance` no longer existed. The owner wants no new deployment for now (2026-12-13). A deployment runs the demo: the four [demo accounts](#demo-accounts) are on, so it must hold no customer data.

| Environment | Link |
| --- | --- |
| Production app | None. A new deployment gets a new address, because the Container Apps environment's domain carries a generated name |
| Production API (`/api/v1`) | None. When deployed it goes through the gateway; the API itself is internal |
| Staging | None yet |

Where a deployment runs:

- **Switzerland North**, resource group `rg-attendance`: the Container Apps environment with the gateway, the API, the worker and the migrations job; Key Vault; the container registry; the log workspace.
- **Italy North (Milan)**: Azure SQL, on Aspire's free serverless offer. Azure refuses SQL servers in Switzerland North for this subscription, and Switzerland West offers none (owner 2026-12-05, "Only SQL in Milan").
- **Azure East US**: the provided Redis Cloud database, which holds only the worker's job locks.

## Deploying

From the repository root, on a machine with the Azure CLI signed in, Docker running, the Node of `.nvmrc` and the Aspire CLI 17.0.0:

```powershell
try {
    $env:Azure__SubscriptionId = "<subscription id>"
    $env:Azure__Location = "switzerlandnorth"
    $env:Azure__ResourceGroup = "rg-attendance"
    $env:ConnectionStrings__redis = "<the provided Redis connection string>"
    ${env:Parameters__operator-sign-in-name} = "<a non-default name>@platform"
    aspire deploy --apphost src/Attendance.AppHost/Attendance.AppHost.csproj --non-interactive
}
finally {
    Remove-Item Env:Azure__SubscriptionId, Env:Azure__Location, Env:Azure__ResourceGroup, Env:ConnectionStrings__redis, Env:Parameters__operator-sign-in-name -ErrorAction SilentlyContinue
}
```

The `finally` clears the values again, so a later `aspire run` or test run in the same shell does not pick up the production values.

One run does everything:

1. It builds the web app (`build-web`) and the four images.
2. It provisions the identities, Key Vault, the environment, Azure SQL and the migrations job.
3. It starts the migrations job and waits for it (`run-migrations`). A failed run stops the deploy, so the API and the worker keep their previous images. It refuses to start while an earlier run is still going, and stops its own run when the deploy stops waiting.
4. It updates the API, the worker and the gateway.

Things to know:

- **Saved values.** The first run saves every value in `%USERPROFILE%\.aspire\deployments\<hash>\`. Later runs reuse them, and a saved value wins over environment variables and command-line arguments. To change one, edit the saved state (CLAUDE.md, Phase 9).
- **The operator.** Keep the sign-in name out of the repository. It counts only on the run that creates the operator, and outside Development the migrator refuses the default `operator@platform`, so a forgotten name fails the deploy before the API and the worker update. The activation code is the Key Vault secret `operator-activation-code`. Sign in with the name and the code once, then set a password and a second step.
- **The database pause.** The free database pauses for the rest of the month when its allowance runs out, an estimated two to three days into each month. Setting the database's `freeLimitExhaustionBehavior` to `BillOverUsage` keeps it running and bills the usage over the allowance.

## Demo accounts

The names and passwords are in the [README](../README.md#demo-accounts).

- **Signing in**: one click on the role's button under "Demo accounts" on the sign-in page (owner request 2026-12-04), or the password alone, for all four (owner decision 2026-12-03). The button fills in the form and sends it like a typed sign-in. The page takes the buttons from `GET /auth/demo-accounts`, which lists the four only while the demo is on and nothing once `demo-accounts` is `false`. Through the API: `POST /auth/sign-in`. That sign-in is enough for the admin's password and second-step resets of an employee too, for 10 minutes after it. Only these four accounts skip the second step: every other platform operator, company admin and manager still needs an authenticator app or a passkey, and employees need one when their company asks for it.
- **Trying a second step**: a visitor may add an authenticator app (with recovery codes) or a passkey to a demo account. An authenticator makes that account ask for its code at sign-in; a passkey is offered but the password alone still works. Changes that need a recent two-step sign-in, such as the admin's employee resets, then ask for that second step too. The next migrations run removes what visitors added.
- **Shared accounts**: each visitor gets their own session, but a password or second step one visitor changes applies to everyone on that account until the next migrations run.
- **Anyone who opens a deployment's sign-in page, or reads the README, can sign in there while the demo is on**, also as a platform operator, with one click or the password alone. That operator sees every company in a list, can create, suspend and resume any company, and can invite an admin into any company whose own admin has not activated yet. Visitors can change or break the demo; running the migrations job again, or `aspire run` locally, puts the four accounts, Demo AG and its team back, and removes any authenticator, passkey or recovery codes visitors added to them.
- **Real customers start on a fresh database with the demo off**: deploy them with the AppHost parameter `demo-accounts` set to `false`, and never switch the demo on where real companies live. Setting `false` on a demo deployment deactivates the four accounts, ends their sessions, and then suspends Demo AG and every company the platform audit records as created by the demo operator, on the next migrations run; every later run with the demo off suspends them again. Admins it invited into other companies are out of its reach. The real operator, `operator@platform`, is never a demo account. Setting it back to `true` restores the four.

## Rate limits

The gateway limits each client address before anything reaches the API. The API adds the limits only it can apply, because only it knows who is signed in. A rate limit answers 429 with the problem code `rate-limited` and a `Retry-After` header. The numbers below are defaults; the bullets under the table say which settings change them and which are fixed in code. The gateway's own `/health` and `/alive` are outside the rate and in-flight limits.

| Where | Counted per | Limit | When it is reached |
| --- | --- | --- | --- |
| Gateway | Client address (IPv4, or IPv6 /64) | Every request: a bucket of 600 that refills by 10 a second; reading the app's `/assets/` (GET or HEAD) costs nothing | 429 |
| Gateway | Client address | 50 requests in flight at once, assets included | 429 |
| Gateway | All clients together | 1,000 requests in flight at once | 429 |
| Gateway | Request | Body up to 1 MB, and 64 KB under `/auth`; an upload must send at least 1 KB a second after its first 5 seconds; gRPC bodies are not accepted | 413 `request-too-large`; a slower upload is cut off; 415 `unsupported-media-type` |
| Gateway | Request | 30 seconds, and 3 minutes for the CSV import | 504 `gateway-timeout` |
| API | Client address | Sign-in steps, activation and passkey sign-in options: 60 a minute | 429 |
| API | Signed-in person | Clock-in and clock-out: 30 a minute | 429 |
| API | Company | Clock-in and clock-out: 1,200 a minute | 429 |
| Accounts | Account | 5 wrong passwords, authenticator or recovery codes, or activation codes in a row block the password, the code steps and activation for 15 minutes; a passkey still signs in | 401 `invalid-credentials`, as for a wrong password; activation answers 400 `activation-code-invalid` |

- **Settings:**
  - `Gateway:RateLimits` (`TokensPerAddress`, `TokensPerPeriod`, `TokenPeriod`, `ConcurrentRequestsPerAddress`, `ConcurrentRequests`, `MaxRequestBodyBytes`, `MinRequestBodyBytesPerSecond`, `RequestTimeout`, `ImportRequestTimeout`);
  - `Auth:SignInAttemptsPerMinute`;
  - `Clocking:ActionsPerUserPerMinute` and `Clocking:ActionsPerCompanyPerMinute`.
- **The 64 KB sign-in limit** is a constant shared by the gateway and the API (`SignInRequests`).
- **Fixed in code:** the lockout (`AccountsRegistration`), the 5-second upload grace period (`GatewayRegistration`) and the one-minute windows of the API's limits.
- **Each running copy keeps its own rate and in-flight counters in memory** (not in Redis), so N copies of the gateway or the API allow N times those numbers. The deployment setup runs 1 to 3 copies of each, so at most 3 times. The Phase 8 load test tunes them. The lockout count is stored with the account in the database, so every copy shares it; the body and time limits apply to each request.
