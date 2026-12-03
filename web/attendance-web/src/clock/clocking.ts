import { queryOptions } from "@tanstack/react-query";
import type { ApiClient } from "../api/client";
import { FailureError, failureOf, readProblem, type Failure } from "../api/problems";
import type { components } from "../api/schema";

export type Shift = components["schemas"]["ShiftResponse"];

export type TimesheetDay = components["schemas"]["TimesheetDayResponse"];

export type Status = components["schemas"]["StatusResponse"];

export type ClockAction = "clock-in" | "clock-out";

export type ClockOutcome =
  | { kind: "recorded"; shift: Shift }
  | { kind: "refused"; failure: Failure }
  | { kind: "unsettled"; failure: Failure; uncertain: boolean; retryAt: number | undefined };

export const statusQueryKey = ["me", "status"] as const;

export const timesheetQueryKey = ["me", "timesheet"] as const;

const settledConflicts: ReadonlySet<string> = new Set([
  "already-clocked-in",
  "not-clocked-in",
  "clock-out-past-limit",
]);

const passingConflicts: ReadonlySet<string> = new Set([
  "request-in-progress",
  "concurrent-change",
  "clock-out-before-clock-in",
]);

const refusedForNow: ReadonlySet<number> = new Set([429, 503]);

const uncertainStatuses: ReadonlySet<number> = new Set([500, 502, 504]);

const keptFor = 10 * 60 * 1000;

const effects: Record<ClockAction, string> = { "clock-in": "In", "clock-out": "Out" };

const pendingKeys = new Map<string, { key: string; action: ClockAction; createdAt: number }>();

export function statusQuery(api: ApiClient) {
  return queryOptions({
    queryKey: statusQueryKey,
    queryFn: async (): Promise<Status> => {
      const { data, error, response } = await api.GET("/api/v1/me/status");
      if (data === undefined) {
        throw new FailureError(failureOf(response, error));
      }

      forgetSettledKeys(data.state);
      return data;
    },
  });
}

function slotOf(person: string, action: ClockAction): string {
  return `${person} ${action}`;
}

export function idempotencyKeyFor(person: string, action: ClockAction): string {
  pendingKeys.delete(slotOf(person, action === "clock-in" ? "clock-out" : "clock-in"));
  const slot = slotOf(person, action);
  const pending = pendingKeys.get(slot);
  if (pending !== undefined) {
    return pending.key;
  }

  const key = crypto.randomUUID();
  pendingKeys.set(slot, { key, action, createdAt: Date.now() });
  return key;
}

function forgetSettledKeys(state: string): void {
  const now = Date.now();
  for (const [slot, pending] of pendingKeys) {
    if (effects[pending.action] === state || now - pending.createdAt > keptFor) {
      pendingKeys.delete(slot);
    }
  }
}

export function forgetIdempotencyKeys(): void {
  pendingKeys.clear();
}

type Attempt =
  | { kind: "recorded"; shift: Shift }
  | { kind: "network" }
  | { kind: "problem"; failure: Failure; status: number; code: string };

function send(api: ApiClient, action: ClockAction, key: string) {
  const params = { header: { "Idempotency-Key": key } };
  return action === "clock-in"
    ? api.POST("/api/v1/me/clock-in", { params })
    : api.POST("/api/v1/me/clock-out", { params });
}

async function attempt(api: ApiClient, action: ClockAction, key: string): Promise<Attempt> {
  try {
    const { data, error, response } = await send(api, action, key);
    if (data !== undefined) {
      return { kind: "recorded", shift: data };
    }

    return {
      kind: "problem",
      failure: failureOf(response, error),
      status: response.status,
      code: readProblem(error)?.code ?? "",
    };
  } catch {
    return { kind: "network" };
  }
}

function passing(result: Attempt): boolean {
  return result.kind === "problem" && result.status === 409 && passingConflicts.has(result.code);
}

function pause(milliseconds: number): Promise<void> {
  return new Promise((resolve) => {
    window.setTimeout(resolve, milliseconds);
  });
}

export async function clock(
  api: ApiClient,
  person: string,
  action: ClockAction,
  retryPauseMilliseconds = 1000,
): Promise<ClockOutcome> {
  const slot = slotOf(person, action);
  const key = idempotencyKeyFor(person, action);
  let result = await attempt(api, action, key);
  if (passing(result)) {
    await pause(retryPauseMilliseconds);
    result = await attempt(api, action, key);
  }

  if (result.kind === "recorded") {
    pendingKeys.delete(slot);
    return { kind: "recorded", shift: result.shift };
  }

  if (result.kind === "network") {
    return { kind: "unsettled", failure: { kind: "network" }, uncertain: true, retryAt: undefined };
  }

  const wait = result.failure.kind === "problem" ? result.failure.retryAfterSeconds : undefined;
  const retryAt = wait === undefined || wait <= 0 ? undefined : Date.now() + wait * 1000;
  if (passing(result) || uncertainStatuses.has(result.status)) {
    return { kind: "unsettled", failure: result.failure, uncertain: true, retryAt };
  }

  if (refusedForNow.has(result.status) && !settledConflicts.has(result.code)) {
    return { kind: "unsettled", failure: result.failure, uncertain: false, retryAt };
  }

  pendingKeys.delete(slot);
  return { kind: "refused", failure: result.failure };
}
