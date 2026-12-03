export const auditActionGroups = {
  auth: [
    "auth.signed-in",
    "auth.signed-in-to-enrol",
    "auth.sign-in-failed",
    "auth.sign-in-refused",
    "auth.signed-out",
    "auth.activated",
    "auth.activation-failed",
    "auth.authenticator-enabled",
    "auth.recovery-codes-renewed",
    "auth.passkey-added",
    "auth.passkey-removed",
  ],
  clock: ["clock.in", "clock.out", "clock.refused", "clock.out-refused"],
  shift: ["shift.added", "shift.corrected", "shift.voided", "shift.flagged"],
  employee: [
    "employee.added",
    "employees.imported",
    "employee.code-reissued",
    "employee.renamed",
    "employee.team-changed",
    "employee.deactivated",
    "employee.reactivated",
    "employee.password-reset",
    "employee.second-factor-reset",
    "employee.data-exported",
  ],
  team: ["team.created", "team.renamed", "team.managers-replaced"],
  company: [
    "company.created",
    "company.admin-added",
    "company.settings-changed",
    "company.suspended",
    "company.resumed",
  ],
  demo: [
    "demo.company-created",
    "demo.team-created",
    "demo.employee-created",
    "demo.employee-restored",
    "demo.managers-restored",
    "demo.account-restored",
    "demo.company-suspended",
    "demo.company-restored",
    "demo.visitor-company-suspended",
  ],
} as const;

export type AuditActionGroup = keyof typeof auditActionGroups;

export type AuditAction = (typeof auditActionGroups)[AuditActionGroup][number];

export const auditActionGroupNames: readonly AuditActionGroup[] = [
  "auth",
  "clock",
  "shift",
  "employee",
  "team",
  "company",
  "demo",
];

const knownActions: ReadonlySet<string> = new Set(Object.values(auditActionGroups).flat());

export function isAuditAction(value: string | null): value is AuditAction {
  return value !== null && knownActions.has(value);
}

export type AuditActor =
  | { kind: "user" }
  | { kind: "operator" }
  | { kind: "system"; job: "missing-clock-out-sweep" | "demo-accounts" | undefined }
  | { kind: "unknown" };

const actorPattern = /^(user|operator|system):([0-9a-z-]{1,64})$/;

export function actorOf(actor: string): AuditActor {
  const match = actorPattern.exec(actor);
  if (match === null) {
    return { kind: "unknown" };
  }

  const [, kind, rest] = match;
  if (kind === "system") {
    return {
      kind: "system",
      job: rest === "missing-clock-out-sweep" || rest === "demo-accounts" ? rest : undefined,
    };
  }

  return kind === "user" ? { kind: "user" } : { kind: "operator" };
}

export function isAuditActorFilter(value: string | null): value is string {
  return value !== null && value.length <= 100 && actorPattern.test(value);
}

export type AuditEntity =
  | { kind: "Shift" | "Employee"; id: string }
  | { kind: "Team" | "Company" | "Account" }
  | { kind: "other" };

const entityPattern = /^(Shift|Employee|Team|Company|Account)\/([0-9a-f]{32})$/;

export function entityOf(entity: string): AuditEntity {
  const match = entityPattern.exec(entity);
  if (match === null) {
    return { kind: "other" };
  }

  const [, kind, hex = ""] = match;
  if (kind === "Shift" || kind === "Employee") {
    return { kind, id: guidOf(hex) };
  }

  return kind === "Team" || kind === "Company" || kind === "Account" ? { kind } : { kind: "other" };
}

function guidOf(hex: string): string {
  return [
    hex.slice(0, 8),
    hex.slice(8, 12),
    hex.slice(12, 16),
    hex.slice(16, 20),
    hex.slice(20),
  ].join("-");
}

export type AuditDetail = { name: string; value: string };

const instantPattern = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(?::\d{2}(?:\.\d+)?)?(?:Z|[+-]\d{2}:\d{2})$/;

export function detailsOf(data: unknown, timeOf: (instant: string) => string): AuditDetail[] {
  if (typeof data !== "object" || data === null || Array.isArray(data)) {
    return [];
  }

  return Object.entries(data).map(([name, value]) => ({ name, value: shownValue(value, timeOf) }));
}

function shownValue(value: unknown, timeOf: (instant: string) => string): string {
  if (typeof value === "string") {
    return instantPattern.test(value) && !Number.isNaN(Date.parse(value)) ? timeOf(value) : value;
  }

  if (typeof value === "number" || typeof value === "boolean") {
    return String(value);
  }

  if (Array.isArray(value)) {
    return value.length === 0 ? "–" : value.map((item) => shownValue(item, timeOf)).join(", ");
  }

  if (typeof value === "object" && value !== null) {
    const parts = Object.entries(value).map(
      ([name, item]) => `${name}: ${shownValue(item, timeOf)}`,
    );
    return parts.length === 0 ? "–" : parts.join("; ");
  }

  return "–";
}
