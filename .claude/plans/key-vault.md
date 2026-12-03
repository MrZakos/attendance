# Key Vault in the deployment setup

Approved 2026-12-03.

Owner pick: "In code, no deploy". Everything below is in publish mode only, and local runs do not change.

- **AppHost:**
  - `AddAzureContainerAppEnvironment("aca")` and `AddAzureKeyVault("vault")` (packages `Aspire.Hosting.Azure.AppContainers` and `Aspire.Hosting.Azure.KeyVault` 17.0.0).
  - Each secret is added with `vault.AddSecret` and passed through `WithEnvironment(name, secretReference)`:
    - `operator-activation-code` to migrations (`Platform__Operator__ActivationCode`);
    - `attendance-api` to the API (`ConnectionStrings__attendance-api`);
    - `attendance-worker` and the Redis connection string to the worker (`ConnectionStrings__attendance-worker`, `ConnectionStrings__redis`).
  - `WithRoleAssignments` pins the exact roles, each on the whole vault (Aspire 17.0.0's own default for an app that references the vault is Key Vault Secrets User, although its XML documentation says Administrator):
    - migrations and the worker: Key Vault Secrets User;
    - the API: Key Vault Secrets User plus Key Vault Crypto Service Encryption User;
    - the gateway: no access.
  - One shared vault (owner 2026-12-03, "Keep one shared vault"): any app with Secrets User can read all four secrets, so one broken-in app exposes every secret, including the other app's database login. One vault per app and roles on single secrets were declined.
  - `src/Attendance.AppHost/data-protection-key.bicep`, added with `AddBicepTemplate`: an RSA 3072 key `data-protection` limited to wrapKey and unwrapKey, whose versionless URI goes to the API as `DataProtection__KeyVaultKeyId`. Aspire and Azure.Provisioning cannot create keys.
- **API:**
  - Packages: `Azure.Extensions.AspNetCore.DataProtection.Keys` 1.6.5 and `Azure.Identity` (newest release at least 14 days old).
  - When `DataProtection:KeyVaultKeyId` is set, `ProtectKeysWithAzureKeyVault(keyId, credential)` uses the managed identity (Aspire's `AZURE_CLIENT_ID`).
  - Outside Development the setting is required and validated on start.
- **Checks:**
  - An `AppHostModelTests` publish-mode test: secrets are Key Vault references, the roles are exact, the gateway has no access, and the key id comes from the template output.
  - A CI step runs `aspire publish`, compiles the Bicep with `az bicep build`, checks the compiled templates (Key Vault references only in migrations, the API and the worker, as container apps or jobs, each with its own identity; no inline values; RBAC only; no role assignment at any scope except AcrPull in `aca` and the exact roles of `migrations-roles-vault`, `api-roles-vault` and `worker-roles-vault`; the key template included), and uploads the output.
  - Locally: `aspire publish` into the scratchpad.
- **Docs:**
  - DECISIONS: section 2, plus section 3 rows; row 246 changes.
  - `docs/threat-model.md:53`.
  - README: Implemented "Secrets", and the Next steps rows "Secrets and keys" and "Hosting" keep only what remains.
  - CLAUDE.md lines 18 and 66-70; `docs/claude-code.md`; `.claude/plans/key-vault.md`.
  - Outside the repo: the spec doc, the summary page and memory.
- **Not in it:** protected authenticator keys (users' keys; the demo accounts no longer have any), the first deployment, and migrations as a job.
- **Before authenticator keys are wrapped:** turn on purge protection on the vault (Aspire leaves it off). A purged key would then make every second factor unrecoverable; today it only ends sessions.
