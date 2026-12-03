# Key Vault in the deployment setup

Approved 2026-12-03.

Owner pick: "In code, no deploy". Everything below is in publish mode only, and local runs do not change.

- **AppHost:**
  - `AddAzureContainerAppEnvironment("aca")` and `AddAzureKeyVault("vault")` (packages `Aspire.Hosting.Azure.AppContainers` and `Aspire.Hosting.Azure.KeyVault` 17.0.0).
  - Each secret is added with `vault.AddSecret` and passed through `WithEnvironment(name, secretReference)`:
    - `operator-activation-code` to migrations (`Platform__Operator__ActivationCode`);
    - `attendance-api` to the API (`ConnectionStrings__attendance-api`);
    - `attendance-worker` and the Redis connection string to the worker (`ConnectionStrings__attendance-worker`, `ConnectionStrings__redis`).
  - `WithRoleAssignments` replaces the default Key Vault Administrator:
    - migrations and the worker: Key Vault Secrets User;
    - the API: Key Vault Secrets User plus Key Vault Crypto Service Encryption User;
    - the gateway: no access.
  - `src/Attendance.AppHost/data-protection-key.bicep`, added with `AddBicepTemplate`: an RSA 3072 key `data-protection` limited to wrapKey and unwrapKey, whose versionless URI goes to the API as `DataProtection__KeyVaultKeyId`. Aspire and Azure.Provisioning cannot create keys.
- **API:**
  - Packages: `Azure.Extensions.AspNetCore.DataProtection.Keys` 1.6.5 and `Azure.Identity` (newest release at least 14 days old).
  - When `DataProtection:KeyVaultKeyId` is set, `ProtectKeysWithAzureKeyVault(keyId, credential)` uses the managed identity (Aspire's `AZURE_CLIENT_ID`).
  - Outside Development the setting is required and validated on start.
- **Checks:**
  - An `AppHostModelTests` publish-mode test: secrets are Key Vault references, the roles are exact, the gateway has no access, and the key id comes from the template output.
  - A CI step runs `aspire publish` with a Bicep check script (Key Vault references with an identity, no inline values, RBAC only, the key template included), runs `az bicep build`, and uploads the output.
  - Locally: `aspire publish` into the scratchpad.
- **Docs:**
  - DECISIONS: section 2, plus section 3 rows; row 246 changes.
  - `docs/threat-model.md:53`.
  - README: Implemented "Secrets", and the Next steps rows "Secrets and keys" and "Hosting" keep only what remains.
  - CLAUDE.md lines 18 and 66-70; `docs/claude-code.md`; `.claude/plans/key-vault.md`.
  - Outside the repo: the spec doc, the summary page and memory.
- **Not in it:** protected authenticator keys (users' keys; the demo accounts no longer have any), the first deployment, and migrations as a job.
