import type { ApiClient } from "../api/client";
import { failureOf, readProblem, type Failure } from "../api/problems";
import { z } from "../app/validation";
import type { Shift } from "../clock/clocking";

export type EditField = "employeeId" | "start" | "end" | "reason";

export type EditOutcome =
  | { kind: "saved"; shift: Shift }
  | { kind: "invalid"; field: EditField; code: string; offsets: readonly string[] }
  | { kind: "stale" }
  | { kind: "failed"; failure: Failure; uncertain: boolean };

export type NewShift = { employeeId: string; start: string; end: string; reason: string };

export type ShiftCorrection = { reason: string; start?: string; end?: string };

type Answer = { data?: Shift; error?: unknown; response: Response };

type Attempt =
  | { kind: "saved"; shift: Shift }
  | { kind: "network" }
  | { kind: "problem"; failure: Failure; status: number; body: unknown };

const editFields: readonly EditField[] = ["employeeId", "start", "end", "reason"];

const passingConflicts: ReadonlySet<string> = new Set(["request-in-progress", "concurrent-change"]);

const keptStatuses: ReadonlySet<number> = new Set([429, 500, 502, 503, 504]);

const uncertainStatuses: ReadonlySet<number> = new Set([500, 502, 504]);

const keptFor = 10 * 60 * 1000;

const pendingKeys = new Map<string, { key: string; createdAt: number }>();

const offsetsSchema = z.object({ offsets: z.array(z.string()).optional() });

function keyFor(fingerprint: string): string {
  const now = Date.now();
  for (const [print, pending] of pendingKeys) {
    if (now - pending.createdAt > keptFor) {
      pendingKeys.delete(print);
    }
  }

  const pending = pendingKeys.get(fingerprint);
  if (pending !== undefined) {
    return pending.key;
  }

  const key = crypto.randomUUID();
  pendingKeys.set(fingerprint, { key, createdAt: now });
  return key;
}

export function forgetEditKeys(): void {
  pendingKeys.clear();
}

async function attempt(send: (key: string) => Promise<Answer>, key: string): Promise<Attempt> {
  try {
    const { data, error, response } = await send(key);
    if (data !== undefined) {
      return { kind: "saved", shift: data };
    }

    return {
      kind: "problem",
      failure: failureOf(response, error),
      status: response.status,
      body: error,
    };
  } catch {
    return { kind: "network" };
  }
}

function passing(result: Attempt): boolean {
  return (
    result.kind === "problem" &&
    result.status === 409 &&
    passingConflicts.has(readProblem(result.body)?.code ?? "")
  );
}

function pause(milliseconds: number): Promise<void> {
  return new Promise((resolve) => {
    window.setTimeout(resolve, milliseconds);
  });
}

function invalidField(body: unknown): EditOutcome | undefined {
  const problem = readProblem(body);
  const field = editFields.find((name) => problem?.errors?.[name] !== undefined);
  if (problem === undefined || field === undefined) {
    return undefined;
  }

  const parsed = offsetsSchema.safeParse(body);
  return {
    kind: "invalid",
    field,
    code: problem.code,
    offsets: parsed.success ? (parsed.data.offsets ?? []) : [],
  };
}

async function edit(
  fingerprint: string,
  send: (key: string) => Promise<Answer>,
  retryPauseMilliseconds: number,
): Promise<EditOutcome> {
  const key = keyFor(fingerprint);
  let result = await attempt(send, key);
  if (passing(result)) {
    await pause(retryPauseMilliseconds);
    result = await attempt(send, key);
  }

  if (result.kind === "saved") {
    pendingKeys.delete(fingerprint);
    return result;
  }

  if (result.kind === "network") {
    return { kind: "failed", failure: { kind: "network" }, uncertain: true };
  }

  if (passing(result) || keptStatuses.has(result.status)) {
    return {
      kind: "failed",
      failure: result.failure,
      uncertain: passing(result) || uncertainStatuses.has(result.status),
    };
  }

  pendingKeys.delete(fingerprint);
  if (result.status === 412) {
    return { kind: "stale" };
  }

  return (
    (result.status === 400 ? invalidField(result.body) : undefined) ?? {
      kind: "failed",
      failure: result.failure,
      uncertain: false,
    }
  );
}

function versionTag(version: string): string {
  return `"${version}"`;
}

export function addShift(
  api: ApiClient,
  actor: string,
  body: NewShift,
  retryPauseMilliseconds = 1000,
): Promise<EditOutcome> {
  return edit(
    JSON.stringify(["add", actor, body]),
    (key) =>
      api.POST("/api/v1/attendance/shifts", {
        params: { header: { "Idempotency-Key": key } },
        body,
      }),
    retryPauseMilliseconds,
  );
}

export function correctShift(
  api: ApiClient,
  actor: string,
  shift: { shiftId: string; version: string },
  body: ShiftCorrection,
  retryPauseMilliseconds = 1000,
): Promise<EditOutcome> {
  return edit(
    JSON.stringify(["correct", actor, shift.shiftId, shift.version, body]),
    (key) =>
      api.PATCH("/api/v1/attendance/shifts/{id}", {
        params: {
          path: { id: shift.shiftId },
          header: { "Idempotency-Key": key, "If-Match": versionTag(shift.version) },
        },
        body,
      }),
    retryPauseMilliseconds,
  );
}

export function voidShift(
  api: ApiClient,
  actor: string,
  shift: { shiftId: string; version: string },
  reason: string,
  retryPauseMilliseconds = 1000,
): Promise<EditOutcome> {
  return edit(
    JSON.stringify(["void", actor, shift.shiftId, shift.version, reason]),
    (key) =>
      api.POST("/api/v1/attendance/shifts/{id}/void", {
        params: {
          path: { id: shift.shiftId },
          header: { "Idempotency-Key": key, "If-Match": versionTag(shift.version) },
        },
        body: { reason },
      }),
    retryPauseMilliseconds,
  );
}
