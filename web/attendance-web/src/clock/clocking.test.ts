import { afterEach, describe, expect, it } from "vitest";
import { createServices } from "../app/services";
import {
  antiforgeryTokens,
  fakeServer,
  json,
  problem,
  testOrigin,
  type Handler,
} from "../test/fakeServer";
import { clock, forgetIdempotencyKeys, statusQuery, type ClockAction } from "./clocking";

const shift = {
  shiftId: "0b9f4f9e-0000-4000-8000-000000000001",
  status: "Open",
  workDate: "2026-12-02",
  clockIn: {
    local: "2026-12-02T08:30:00+01:00",
    utc: "2026-12-02T07:30:00Z",
    timeZone: "Europe/Zurich",
    source: "time.now",
    verified: true,
  },
  clockOut: null,
  durationSeconds: null,
  manual: false,
  corrected: false,
  version: "1",
};

const person = "6f1c2c6e-2a4b-4f5e-9a51-0e7d3b9b1a99";

const colleague = "0d6b9a52-3f0e-4c3a-8e2a-5b1f7c9d4e21";

function clockServer(...answers: Handler[]) {
  let call = 0;
  const standing = { state: "In" };
  const server = fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "GET /api/v1/me/status": () =>
      json(200, {
        state: standing.state,
        since: shift.clockIn.utc,
        openShift: standing.state === "In" ? shift : null,
        flaggedShifts: [],
        timeZone: "Europe/Zurich",
      }),
    "POST /api/v1/me/clock-out": () => json(200, { ...shift, status: "Closed" }),
    "POST /api/v1/me/clock-in": (request) => {
      const answer = answers[Math.min(call, answers.length - 1)];
      call += 1;
      if (answer === undefined) {
        throw new Error("No answer scripted.");
      }

      return answer(request);
    },
  });
  const { api, queryClient } = createServices(testOrigin, server.send);
  const keys = () =>
    server.requests
      .filter((request) => request.url.endsWith("/clock-in"))
      .map((request) => request.headers.get("Idempotency-Key"));
  return { api, queryClient, server, keys, standing };
}

const recorded: Handler = () => json(201, shift);
const lost: Handler = () => Promise.reject(new TypeError("Failed to fetch"));

async function tapTwice(
  api: ReturnType<typeof clockServer>["api"],
  action: ClockAction = "clock-in",
) {
  return [await clock(api, person, action, 0), await clock(api, person, action, 0)];
}

afterEach(() => {
  forgetIdempotencyKeys();
});

describe("a clock action", () => {
  it("sends no body, and a new key for each recorded tap", async () => {
    const { api, server, keys } = clockServer(recorded);

    const outcomes = await tapTwice(api);

    expect(outcomes.map((outcome) => outcome.kind)).toEqual(["recorded", "recorded"]);
    const [first, second] = keys();
    expect(first).toMatch(/^[0-9a-f-]{36}$/);
    expect(second).not.toBe(first);
    const sent = server.requests.find((request) => request.url.endsWith("/clock-in"));
    expect(await sent?.text()).toBe("");
  });

  it("keeps its key after a lost answer, so the retry cannot record twice", async () => {
    const { api, keys } = clockServer(lost, recorded);

    const outcomes = await tapTwice(api);

    expect(outcomes.map((outcome) => outcome.kind)).toEqual(["unsettled", "recorded"]);
    expect(outcomes[0]).toMatchObject({ uncertain: true });
    const [first, second] = keys();
    expect(second).toBe(first);
  });

  it("keeps its key while the time service is down, and says when to try again", async () => {
    const { api, keys } = clockServer(
      () => problem(503, "time-source-unavailable", { "Retry-After": "30" }),
      recorded,
    );

    const [down, retried] = await tapTwice(api);

    expect(down).toMatchObject({
      kind: "unsettled",
      uncertain: false,
      failure: { status: 503, code: "time-source-unavailable", retryAfterSeconds: 30 },
    });
    expect(retried?.kind).toBe("recorded");
    expect(new Set(keys()).size).toBe(1);
  });

  it("drops its key after a stored refusal", async () => {
    const { api, keys } = clockServer(() => problem(409, "already-clocked-in"));

    const outcomes = await tapTwice(api);

    expect(outcomes.map((outcome) => outcome.kind)).toEqual(["refused", "refused"]);
    expect(new Set(keys()).size).toBe(2);
  });

  it("tries once more with the same key when the server was busy with it", async () => {
    const { api, keys } = clockServer(() => problem(409, "request-in-progress"), recorded);

    const outcome = await clock(api, person, "clock-in", 0);

    expect(outcome.kind).toBe("recorded");
    expect(keys()).toHaveLength(2);
    expect(new Set(keys()).size).toBe(1);
  });

  it("keeps its key after a server error, since the action may have gone through", async () => {
    const { api, keys } = clockServer(() => problem(500, "server-error"), recorded);

    const [failed, retried] = await tapTwice(api);

    expect(failed).toMatchObject({ kind: "unsettled", uncertain: true });
    expect(retried?.kind).toBe("recorded");
    expect(new Set(keys()).size).toBe(1);
  });

  it("drops a kept key once a status read shows that the action took effect", async () => {
    const { api, queryClient, keys } = clockServer(lost, recorded);

    await clock(api, person, "clock-in", 0);
    await queryClient.fetchQuery(statusQuery(api));
    await clock(api, person, "clock-in", 0);

    expect(new Set(keys()).size).toBe(2);
  });

  it("drops a key that a 503 kept once a later lost answer shows as taken effect", async () => {
    const { api, queryClient, keys } = clockServer(
      () => problem(503, "time-source-unavailable", { "Retry-After": "5" }),
      lost,
      recorded,
    );

    await clock(api, person, "clock-in", 0);
    await clock(api, person, "clock-in", 0);
    await queryClient.fetchQuery(statusQuery(api));
    await clock(api, person, "clock-in", 0);

    const [first, second, third] = keys();
    expect(second).toBe(first);
    expect(third).not.toBe(first);
  });

  it("keeps a key while the status does not yet show the action, so a retry replays it", async () => {
    const { api, queryClient, keys, standing } = clockServer(lost, recorded);
    standing.state = "Out";

    await clock(api, person, "clock-in", 0);
    await queryClient.fetchQuery(statusQuery(api));
    await clock(api, person, "clock-in", 0);

    expect(new Set(keys()).size).toBe(1);
  });

  it("keeps the key of a refusal that stored nothing, even after a status read", async () => {
    const { api, queryClient, keys, standing } = clockServer(
      () => problem(503, "time-source-unavailable", { "Retry-After": "5" }),
      recorded,
    );

    standing.state = "Out";

    await clock(api, person, "clock-in", 0);
    await queryClient.fetchQuery(statusQuery(api));
    await clock(api, person, "clock-in", 0);

    expect(new Set(keys()).size).toBe(1);
  });

  it("drops a kept clock-in key when the person clocks out, so it can never replay later", async () => {
    const { api, keys } = clockServer(lost, recorded);

    await clock(api, person, "clock-in", 0);
    await clock(api, person, "clock-out", 0);
    await clock(api, person, "clock-in", 0);

    expect(new Set(keys()).size).toBe(2);
  });

  it("gives another person a key of their own", async () => {
    const { api, keys } = clockServer(lost);

    await clock(api, person, "clock-in", 0);
    await clock(api, colleague, "clock-in", 0);

    expect(new Set(keys()).size).toBe(2);
  });
});
