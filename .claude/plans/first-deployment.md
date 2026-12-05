# First deployment to Azure with `aspire deploy`

Approved 2026-12-05.

## Context

The owner asked to deploy with `aspire deploy`, using the Redis Cloud connection string they gave, with every other setting filled in automatically. Until now the deployment setup existed only in code (owner 2026-12-03, "In code, no deploy"); this request reverses that.

Publishing the current AppHost (`aspire publish` into the scratchpad) showed that the published apps cannot run:

1. Aspire's Azure SQL accepts only Entra ID sign-ins (`azureADOnlyAuthentication: true`). The API and the worker expect SQL logins with passwords (`attendance-api` and `attendance-worker` parameters), which Azure SQL refuses and which nothing creates in publish mode (`LoginBootstrapper` logs "managed elsewhere").
2. SqlClient 7.1.1 moved Entra authentication into `Microsoft.Data.SqlClient.Extensions.Azure`, so even the migrator's `Authentication="Active Directory Default"` string fails today.
3. Outside Development the gateway and the API refuse to start without `Ingress:TrustedNetworks` and `Gateway:TrustedNetworks`, which publish mode never sets.
4. `Auth:PasskeyServerDomain` must be the production host, which is the gateway's Container Apps address, unknown before the environment exists.
5. Container Apps never starts the migrations job, and the API image only contains the web app if someone ran the Vite build first.

Owner answers (2026-12-05): fix first, then deploy; region Switzerland North; Azure SQL stays on Aspire's free serverless offer.

## Approach

One pull request makes the publish output runnable. The deploy runs from that branch, problems found live get fixed in the same pull request, and it merges once CI passes and the independent review is clean. The merged tree equals the deployed tree.

### 1. Database access with managed identities (no passwords)

- **SqlClient's Azure package:** add `Microsoft.Data.SqlClient.Extensions.Azure` 7.1.1 (MIT, published 2026-09-29, matching SqlClient 7.1.1) to `Directory.Packages.props` and reference it from `src/Attendance.Infrastructure`. A unit test checks that SqlClient finds a provider for `ActiveDirectoryManagedIdentity` and `ActiveDirectoryDefault`.
- **AppHost, publish mode** (`src/Attendance.AppHost/Program.cs`):
  - Create `api-identity` and `worker-identity` explicitly (`AddAzureUserAssignedIdentity`) and attach them with `WithAzureUserAssignedIdentity`, so the AppHost can read their `clientId` outputs. The module names stay the same, so the vault role modules keep theirs.
  - Build the API's and the worker's connection strings from the SQL server's FQDN: `Server=tcp:{fqdn},1433;Database=attendance;Encrypt=True;Authentication=Active Directory Managed Identity;User Id={own clientId}`. They hold no secret, so they become plain settings. The `attendance-api` and `attendance-worker` parameters and vault secrets go away.
  - Migrations gets `Database__ApiLogin__Name=attendance_api` and `Database__ApiLogin__ClientId`, and the same for `attendance_worker`.
  - The API loses Key Vault Secrets User, since it no longer reads any secret, and keeps only Key Vault Crypto Service Encryption User for the data protection key. Only migrations (the operator code) and the worker (Redis) read secrets.
  - Container Apps' own `autoConfigureDataProtection`, which Aspire turns on for the API, is turned off. The API keeps its own key ring, in the database and wrapped by the vault key.
- **Migrator logins** (`src/Attendance.MigrationService/LoginBootstrapper.cs` and `DatabaseLoginOptions.cs`):
  - A login has either `Password` (a SQL login, as today locally) or `ClientId` (Entra).
  - For a client id, one transaction creates a contained user under the local name. The SID is computed in T-SQL as `CONVERT(varbinary(16), CAST(@clientId AS uniqueidentifier))` and rendered with style 1, as Aspire's own script does: `CREATE USER [attendance_api] WITH SID = 0x…, TYPE = E`.
  - It drops and recreates the user when an older identity left a different SID, and adds it to `attendance_app` or `attendance_jobs`.
  - Setting both, or a client id that is not a GUID, fails the run.
  - User names and grants stay the same, so `DatabaseSecurityTests` still pins them.
  - The SQL Server 2022 container cannot run `TYPE = E`, so a unit test pins the generated statement.
- **Row-level security stays as it is.** In Azure the migrator is a `db_owner` member (Aspire's deployment script), not `dbo`. Nothing it does needs the predicate's dbo exemption:
  - migrations write data only in the accounts context, which has no row-level security;
  - demo seeding and the operator work through company-scoped contexts or the accounts context;
  - the `EXECUTE AS OWNER` procedures still run as `dbo`.

  A new end-to-end test proves this. It runs the migrator against an empty database as a SQL login that is a `db_owner` member but not `dbo`, with the demo on and no login passwords, and checks that migrations, demo seeding and the owner-run procedures work. Recorded limitation: a future migration that changes company rows across companies must run per company (or change the predicate), because in Azure the migrator is filtered like any other user.

### 2. Forwarded headers behind Container Apps

Container Apps ingress (Envoy) appends the address it saw to `X-Forwarded-For`; Microsoft's ingress overview says "only the rightmost IP is provided by Azure Container Apps". Envoy's own addresses, and the gateway's on the internal hop, are private.

- `TrustedForwarding` (service defaults) also reads `<section>:ForwardLimit`: 1 by default, 1 or 2 allowed. `RequireHeaderSymmetry` stays off.
- In publish mode the AppHost sets both services' trusted networks to the private ranges `10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16` and `100.64.0.0/10` (the last covers Container Apps' reserved `100.100.x` ranges). It also sets `Gateway__ForwardLimit=2` on the API.
  - The gateway takes one hop: the address Envoy saw. Anything the client sent is ignored, and YARP then sends exactly that client on.
  - At the API, Envoy may append the gateway's address. Two hops through trusted private addresses yield the client either way.
- Unit tests cover these header shapes:
  - a spoofed entry before the real client;
  - the client followed by a private gateway address, with one `X-Forwarded-Proto` entry;
  - the client alone.

### 3. Passkey domain from the gateway's address

In publish mode, the API's `Auth__PasskeyServerDomain` becomes `gateway.{aca default domain}`, built from the `aca` output so that the API and the gateway don't reference each other. That is the gateway's public host, and `PasskeyRules.IsProductionDomain` accepts it. The `passkey-server-domain` parameter remains for run mode only (`localhost`). Recorded limitation: a custom domain later, or a recreated environment, orphans passkeys made before it.

### 4. One `aspire deploy` does the whole job (publish-mode pipeline steps)

- **`build-web`**, required by `build-api`: it runs `NodeRequirement.EnsureAsync`, then `npm ci` and `npm run build` in `web/attendance-web`, so the API image carries `wwwroot`. `dotnet build` still never needs Node.
- **`run-migrations`:**
  - It runs after the migrations job holds the new image and after `migrations-roles-sql` is provisioned.
  - It starts an execution with `Azure.ResourceManager.AppContainers` 1.6.0 (MIT, 2026-09-16; AppHost only), using Aspire's `ITokenCredentialProvider` and the configured subscription and resource group.
  - It waits until the execution succeeds or fails, up to 65 minutes (two 30-minute attempts). A failure fails the deploy.
  - It is ordered before the API and worker deploy steps; the exact step names come from `aspire deploy --list-steps` after the change. If Aspire 17 cannot order the job before the apps, it runs right after them, and the minutes of errors on a first deploy are recorded as a limitation.

### 5. Checks

- `tests/Attendance.EndToEnd.Tests/AppHostModelTests.cs`, publish mode:
  - the vault holds only `operator-activation-code` and `redis`;
  - the roles are Secrets User for migrations and the worker, and only Crypto Service Encryption User for the API;
  - the API's and the worker's connection strings use managed identity, each with its own `clientId` output (not `principalId`), and no password;
  - `AZURE_CLIENT_ID` is still each app's own `clientId`;
  - migrations gets both logins' names and client ids;
  - the trusted networks, the forward limit and the passkey domain are as above.
- `DatabaseSecurityTests`: also require the policy to be schema-bound (`is_schema_bound`), plus the new non-dbo migrator test.
- `.github/scripts/check-published-bicep.py`:
  - only migrations and the worker read Key Vault references;
  - `api-roles-vault` grants only the wrap role;
  - the only `*-roles-sql` module is `migrations-roles-sql`.
- README: the copy of `Program.cs` is updated with the file (`ReadmeTests`).
- Verify locally: `dotnet build -c Release` with 0 warnings, then `dotnet test -c Release`, plus `aspire publish` into the scratchpad, `az bicep build` on every template, and the check script.

### 6. Deploy (values stay out of the repository)

The settings are environment variables of the one `aspire deploy --non-interactive` process only:

- `Azure__SubscriptionId`: the signed-in default subscription;
- `Azure__Location=switzerlandnorth` and `Azure__ResourceGroup=rg-attendance` (that group does not exist yet);
- `ConnectionStrings__redis`: the given Redis string (`AddConnectionString` reads `ConnectionStrings:redis`);
- `Parameters__operator-sign-in-name`: a generated non-default `ops-<random>@platform`, told to the owner in chat only;
- `demo-accounts`: stays `true`.

Aspire generates the operator activation code itself and keeps it in Key Vault and in its deployment state file (`%USERPROFILE%\.aspire\deployments\...`), as documented. Every needed resource provider is already registered, and the subscription has no SQL server yet, so the free offer is available.

A first deploy can fail a revision while Key Vault role assignments propagate. One re-run of the deploy is expected.

### 7. Smoke test on the live gateway

- `/health` answers 200.
- The migrations job's last execution succeeded.
- `GET /auth/demo-accounts` lists four accounts.
- Signing in as `employee@demo` works over https. This proves the `__Host-` cookies, antiforgery and the forwarded scheme.
- A clock-in with an `Idempotency-Key` returns 201 with an external time, and the status then shows the person clocked in. Then clock out.
- Passkey options carry the gateway's host as the RP ID.
- New `DataProtectionKeys` rows are wrapped with the vault key.
- The worker's job runs end `completed` (in the dashboard or the Container Apps logs), which proves Redis.
- For one revision, both apps log `Microsoft.AspNetCore.HttpOverrides` at Debug. Signing in must then produce no "Unknown proxy" lines; this setting is removed afterwards.
- The web app loads in a browser with no CSP errors.

### 8. Docs

- CLAUDE.md: the Phase 9 bullets (deployed, identities, logins, forwarding, passkey domain, the job start) and the known constraints (SqlClient's Azure package, `ConnectionStrings__redis`).
- DECISIONS.md: the decisions and limitations. The free serverless database pauses for the rest of the month after about 2 to 3 days, because the worker keeps it awake; `freeLimitExhaustionBehavior: BillOverUsage` is the one-line way out.
- README: Next steps and a "Deploying" section.
- `docs/threat-model.md`: the database identities, forwarding trust, and the public demo operator. With demo accounts on, anyone can list every company, which is fine only while no real customer data is there.
- `docs/claude-code.md`, and `.claude/plans/first-deployment.md` with a row in `.claude/plans/README.md`.
- Outside the repo: the spec doc's section 7 and decision log, the summary page and memory.

## Not in it

- Changing the row-level security predicate.
- A custom domain, staging, deployment from GitHub Actions, and alerts.
- Protected authenticator keys and Key Vault purge protection.
- Production monitoring, beyond the Aspire dashboard Container Apps hosts.

## Cost and risks

- The three always-on apps cost about $40 to $140 a month, plus about $5 for the registry and log ingestion. The database is free, with the monthly pause above.
- The Aspire dashboard component (preview) or the free SQL offer may be unavailable in Switzerland North. If so, the deploy fails in provisioning and I report it before changing the region or the dashboard.
- The Redis password was pasted into the chat. Rotating it in Redis Cloud afterwards is advisable.
