import { afterEach, describe, expect, it } from "vitest";
import { createServices } from "../app/services";
import {
  antiforgeryTokens,
  fakeServer,
  json,
  problem,
  readBody,
  testOrigin,
  type Handler,
} from "../test/fakeServer";
import { anna, closedShift } from "../test/team";
import { addShift, correctShift, forgetEditKeys, voidShift } from "./shiftEdits";

const manager = "6f1c2c6e-2a4b-4f5e-9a51-0e7d3b9b1a95";

const colleague = "0d6b9a52-3f0e-4c3a-8e2a-5b1f7c9d4e21";

const shift = closedShift(
  "0b9f4f9e-0000-4000-8000-000000000031",
  "2026-10-20",
  "2026-10-20T06:00:00Z",
  "2026-10-20T15:00:00Z",
);

const newShift = {
  employeeId: anna,
  start: "2026-10-21T08:00",
  end: "2026-10-21T12:00",
  reason: "Forgot to clock",
};

function editServer(...answers: Handler[]) {
  let call = 0;
  const answer: Handler = (request) => {
    const next = answers[Math.min(call, answers.length - 1)];
    call += 1;
    if (next === undefined) {
      throw new Error("No answer scripted.");
    }

    return next(request);
  };
  const server = fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "POST /api/v1/attendance/shifts": answer,
    [`PATCH /api/v1/attendance/shifts/${shift.shiftId}`]: answer,
    [`POST /api/v1/attendance/shifts/${shift.shiftId}/void`]: answer,
  });
  const { api } = createServices(testOrigin, server.send);
  const sent = () => server.requests.filter((request) => request.url.includes("/attendance/"));
  const keys = () => sent().map((request) => request.headers.get("Idempotency-Key"));
  return { api, sent, keys };
}

function lost(): Response {
  throw new TypeError("Failed to fetch");
}

const saved: Handler = () => json(201, { ...shift, manual: true });

describe("A manager's shift change", () => {
  afterEach(() => {
    forgetEditKeys();
  });

  it("keeps its key after a lost answer, so saving the same change again replays it", async () => {
    const { api, keys } = editServer(lost, saved);

    const first = await addShift(api, manager, newShift);
    const second = await addShift(api, manager, newShift);

    expect(first).toEqual({ kind: "failed", failure: { kind: "network" }, uncertain: true });
    expect(second.kind).toBe("saved");
    expect(keys()[1]).toBe(keys()[0]);
  });

  it("takes a new key once anything in the change differs", async () => {
    const { api, keys } = editServer(lost, saved);

    await addShift(api, manager, newShift);
    await addShift(api, manager, { ...newShift, end: "2026-10-21T12:30" });

    expect(keys()[1]).not.toBe(keys()[0]);
  });

  it("drops its key once saved, so the same change later is a new request", async () => {
    const { api, keys } = editServer(saved);

    await addShift(api, manager, newShift);
    await addShift(api, manager, newShift);

    expect(keys()[1]).not.toBe(keys()[0]);
  });

  it("keeps the key apart for each manager", async () => {
    const { api, keys } = editServer(lost);

    await addShift(api, manager, newShift);
    await addShift(api, colleague, newShift);

    expect(keys()[1]).not.toBe(keys()[0]);
  });

  it("tries a busy request once more with the same key", async () => {
    const { api, keys } = editServer(() => problem(409, "request-in-progress"), saved);

    const outcome = await addShift(api, manager, newShift, 0);

    expect(outcome.kind).toBe("saved");
    expect(keys()).toHaveLength(2);
    expect(keys()[1]).toBe(keys()[0]);
  });

  it("keeps the key after a refusal for now, without calling the outcome uncertain", async () => {
    const { api, keys } = editServer(
      () => problem(429, "rate-limited", { "Retry-After": "7" }),
      saved,
    );

    const first = await addShift(api, manager, newShift);
    await addShift(api, manager, newShift);

    expect(first).toMatchObject({
      kind: "failed",
      uncertain: false,
      failure: { status: 429, code: "rate-limited", retryAfterSeconds: 7 },
    });
    expect(keys()[1]).toBe(keys()[0]);
  });

  it("reads the field and both offsets of a time that happened twice", async () => {
    const { api, keys } = editServer(
      () =>
        json(400, {
          status: 400,
          code: "offset-required",
          errors: { start: ["This local time happened twice; send it with its offset."] },
          offsets: ["+02:00", "+01:00"],
        }),
      saved,
    );

    const outcome = await addShift(api, manager, { ...newShift, start: "2026-10-25T02:30" });
    await addShift(api, manager, { ...newShift, start: "2026-10-25T02:30" });

    expect(outcome).toEqual({
      kind: "invalid",
      field: "start",
      code: "offset-required",
      offsets: ["+02:00", "+01:00"],
    });
    expect(keys()[1]).not.toBe(keys()[0]);
  });

  it("sends a correction with the version read, quoted, and reports a stale one", async () => {
    const { api, sent } = editServer(() => problem(412, "stale-version"));

    const outcome = await correctShift(api, manager, shift, {
      reason: "Left earlier",
      end: "2026-10-20T16:30",
    });

    expect(outcome).toEqual({ kind: "stale" });
    const request = sent()[0];
    expect(request?.method).toBe("PATCH");
    expect(request?.headers.get("If-Match")).toBe('"3"');
    expect(request === undefined ? undefined : await readBody(request)).toEqual({
      reason: "Left earlier",
      end: "2026-10-20T16:30",
    });
  });

  it("voids with the reason and the version read", async () => {
    const { api, sent } = editServer(() => json(200, { ...shift, status: "Voided" }));

    const outcome = await voidShift(api, manager, shift, "Entered twice");

    expect(outcome.kind).toBe("saved");
    const request = sent()[0];
    expect(request?.headers.get("If-Match")).toBe('"3"');
    expect(request === undefined ? undefined : await readBody(request)).toEqual({
      reason: "Entered twice",
    });
  });

  it("reports a refusal of the whole change as final", async () => {
    const { api, keys } = editServer(() => problem(409, "shift-overlaps"), saved);

    const outcome = await addShift(api, manager, newShift);
    await addShift(api, manager, newShift);

    expect(outcome).toMatchObject({
      kind: "failed",
      uncertain: false,
      failure: { status: 409, code: "shift-overlaps" },
    });
    expect(keys()[1]).not.toBe(keys()[0]);
  });
});
