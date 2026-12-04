# Attendance: CPU, memory and scale rules for each service in the AppHost

## Context

The owner asked on 2026-12-03: "apphost - add CPU and memory for each service + scale rules". This affects only the deployment setup that `aspire publish` writes. Nothing is deployed ("In code, no deploy").

**Today's published Bicep** (main 90778b4):
- migrations, api, gateway and worker are each a Container App with `scale: { minReplicas: 1 }`.
- None sets a maximum, so Azure's default of 10 applies.
- None sets CPU or memory.
- None has a scale rule. The gateway, which has ingress, falls back to Azure's default HTTP rule of 10 concurrent requests.
- The migrator exits when it is done, so as an always-on app Azure would restart it over and over. CLAUDE.md already says it must become a job in Phase 9.

**The owner's picks:**
1. **"1 to 3, grow on load"** for the gateway and the API. The worker stays at exactly 1.
2. **"Make it a one-time job"** for migrations.
3. **"Use the table"** for sizes:

| Service | CPU | Memory | Copies | Scale rules |
| --- | --- | --- | --- | --- |
| gateway | 0.5 | 1Gi | 1 to 3 | HTTP: 100 concurrent requests per copy |
| api | 1 | 2Gi | 1 to 3 | HTTP: 50 concurrent requests per copy; CPU above 70% |
| worker | 0.25 | 0.5Gi | exactly 1 | none |
| migrations | 0.5 | 1Gi | one run per start (manual job) | none |

**Architectural concerns, named before any code:**
- **Rate limits.** The gateway and the API count their rate and in-flight limits per copy (README "Rate limits"; CLAUDE.md `ApiRateLimits`). Three copies allow up to 3 times the README numbers. The maximum of 3 bounds that, and the docs will say so.
- **Worker.** Its jobs run under the Redis lock (`JobRunner`), so a second copy would be safe but would only report `lock-held`. Exactly one copy keeps the schedule alive; scaling to zero would stop the sweep.
- **API state across copies.** It is already safe:
  - the key ring is in SQL, wrapped by Key Vault;
  - sessions and idempotency are in SQL;
  - HybridCache is documented as up to 60 s stale across replicas;
  - `TimeSourceHealth` is per process, so each copy learns provider health on its own.
- **Migrations as a manual job.**
  - Container Apps does not honour `WaitForCompletion`. A deployment must start the job (`az containerapp job start`) and see it succeed before the new API and worker revisions take traffic. Until then, the API fails its health check and is restarted, so nothing is served from a missing schema.
  - This is written into the Phase 9 hosting row; deployment is not built here.
  - The publish check already covers `Microsoft.App/jobs`, with the same secrets and identity rules.
- **Container Apps facts** (Microsoft Learn: containers, scale-app, jobs; read 2026-12-03):
  - In the Consumption profile, CPU and memory pairs run from 0.25/0.5Gi to 4/8Gi in 0.25 steps, with memory always twice the CPU. Our environment is a workload-profiles environment with the Consumption profile (`aca.bicep`).
  - The HTTP rule's metadata key is `concurrentRequests`. With several rules, scaling starts when any rule's condition is met.
  - **Not on those pages; marked unverified until a deployment:**
    - the CPU rule's shape (`custom.type: cpu`, metadata `type: Utilization`, `value: 70`), which follows the KEDA cpu scaler;
    - that a CPU rule cannot scale to zero. That does not matter here: the minimum is 1.

## Work

The work happens in a new worktree, `C:\Dev\attendance-wt`, on branch `container-sizes` from origin/main 90778b4. `C:\Dev\attendance` stays untouched for the owner's `aspire run`.

- **`src/Attendance.AppHost/Program.cs`**, in the publish-only `else` branch beside the Key Vault code, so local runs are unchanged:
  - `migrations` → `.PublishAsAzureContainerAppJob((_, job) => ...)`: the manual trigger, Aspire's default 1800 s replica timeout, and its size.
  - `api`, `gateway` and `worker` → `.PublishAsAzureContainerApp((_, app) => ...)`: size, minimum 1, maximum, and rules, as in the table.
  - Small static local functions at the end of the file, like `VaultSecret`:
    - `Size(containers, cpu, memory)` sets `AppContainerResources` on the single container.
    - `Scale(scale, maxReplicas, params rules)` sets the minimum to 1, the maximum, and the rules.
    - `ConcurrentRequestsRule(perCopy)` builds the HTTP rule; `CpuRule(percent)` builds the custom `cpu` rule.
  - One constant gives the gateway's and the API's maximum of 3.
  - Types come from `Azure.Provisioning.AppContainers`, which `Aspire.Hosting.Azure.AppContainers` 17.0.0 already brings in, so no new package.
- **`.github/scripts/check-published-bicep.py`** gains rules rather than copies of the numbers:
  - every container app and job sets CPU and memory as a valid Consumption pair. The check reads both a plain number and Bicep's `[json('0.5')]`.
  - every container app sets a maximum and a minimum of at least 1.
  - the worker has a minimum and a maximum of exactly 1.
  - migrations is a `Microsoft.App/jobs` with a `Manual` trigger, and no container app is named migrations.
- **README.md:**
  - the "The AppHost" sentence adds each app's CPU, memory and copies, and migrations as a one-time job;
  - the `Program.cs` copy in the fold is refreshed (`ReadmeTests` requires it);
  - the "Each running copy..." rate-limit bullet says that in Azure the gateway and the API run 1 to 3 copies, so at most 3 times the numbers;
  - the Hosting row in Next steps changes "migrations as a job" to "starting the migrations job on each deployment before the new API and worker revisions".
- **CLAUDE.md, Phase 9 bullets:**
  - migrations publish as a manual job, and the deployment starts it;
  - the sizes, copies and rules, and why the worker is exactly 1;
  - the publish check's new rules.
- **DECISIONS.md section 2:** three 2026-12-03 rows, one per pick, each with what was declined.
- **`.claude/plans/container-sizes-and-scale.md`:** this plan, plus a row in `.claude/plans/README.md`.
- **`docs/claude-code.md`:** a row for this pull request.
- **Outside the repo, after the merge:**
  - the spec doc: section 7 bullet, the decision log rows, and Phase 9 no longer needing "migrations as a job";
  - the summary page: the hosting fact;
  - memory: one line.

## Verification

- **Build and tests:** `dotnet build -c Release` (warnings as errors) and `Attendance.Architecture.Tests`, where `ReadmeTests` must pass with the refreshed copy.
- **Publish:** `aspire publish` into the scratchpad, then `az bicep build` on every template, then the check script. In the Bicep, read:
  - each app's `resources`, `scale` and `rules`;
  - migrations as `Microsoft.App/jobs` with `triggerType: 'Manual'`;
  - that the Key Vault references and roles are unchanged.

  Afterwards delete `%USERPROFILE%\.aspire\deployments\<hash>` and the scratchpad output.
- **Checker mutation cases** on copies of the compiled JSON. Each must fail:
  - an app without resources;
  - 0.5 CPU with 2Gi;
  - 0.3 CPU;
  - no maximum;
  - a minimum of 0;
  - a worker maximum of 2;
  - migrations as a container app;
  - migrations with a Schedule trigger.

  The unchanged output passes.
- **Checks:** `dotnet format --verify-no-changes`, a CR count of 0 in changed files, and gitleaks on the branch.
- **Review and merge:**
  - an independent review agent in rounds, until nothing above minor remains;
  - CI green, including the publish and check steps;
  - squash-merge with `--match-head-commit`, delete the branch, remove the worktree.
  - There are no screen changes, so no screenshots.
- **Not run:**
  - the end-to-end suite locally (CI only);
  - a real deployment, so the CPU rule's shape and the job start stay unverified in Azure, and the pull request says so.
