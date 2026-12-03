import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it } from "vitest";
import {
  antiforgeryTokens,
  employeeSession,
  fakeServer,
  json,
  problem,
  type Handler,
} from "../test/fakeServer";
import { renderApp } from "../test/renderApp";
import { forgetIdempotencyKeys } from "./clocking";

const clockIn = {
  local: "2026-12-02T08:30:00+01:00",
  utc: "2026-12-02T07:30:00Z",
  timeZone: "Europe/Zurich",
  source: "time.now",
  verified: true,
};

const openShift = {
  shiftId: "0b9f4f9e-0000-4000-8000-000000000001",
  status: "Open",
  workDate: "2026-12-02",
  clockIn,
  clockOut: null,
  durationSeconds: null,
  manual: false,
  corrected: false,
  version: "1",
};

const closedShift = {
  ...openShift,
  status: "Closed",
  clockOut: { ...clockIn, local: "2026-12-02T17:02:00+01:00", utc: "2026-12-02T16:02:00Z" },
  durationSeconds: 30720,
  version: "2",
};

const flaggedShift = {
  ...openShift,
  shiftId: "0b9f4f9e-0000-4000-8000-000000000002",
  status: "MissingClockOut",
  workDate: "2026-12-01",
  clockIn: { ...clockIn, utc: "2026-12-01T07:30:00Z" },
};

const statusOf = (open: object | null, flagged: object[] = []) => ({
  state: open === null ? "Out" : "In",
  since: open === null ? null : clockIn.utc,
  openShift: open,
  flaggedShifts: flagged,
  timeZone: "Europe/Zurich",
});

function clockServer(routes: Record<string, Handler>, open: object | null = null) {
  let current = open;
  return fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "GET /auth/session": () => json(200, employeeSession),
    "GET /api/v1/me/status": () => json(200, statusOf(current)),
    ...Object.fromEntries(
      Object.entries(routes).map(([route, handler]) => [
        route,
        async (request: Request) => {
          const answer = await handler(request);
          if (answer.status === 201) {
            current = openShift;
          } else if (answer.status === 200) {
            current = null;
          }

          return answer;
        },
      ]),
    ),
  });
}

afterEach(() => {
  forgetIdempotencyKeys();
});

describe("the clock", () => {
  it("clocks in with one tap and announces the time the service recorded", async () => {
    const user = userEvent.setup();
    const server = clockServer({ "POST /api/v1/me/clock-in": () => json(201, openShift) });
    renderApp("/clock", server);

    expect(await screen.findByRole("heading", { name: "Clocked out" })).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Clock in" }));

    expect(await screen.findByRole("status")).toHaveTextContent(/Clocked in at 8:30\sAM\./);
    expect(await screen.findByRole("heading", { name: "Clocked in" })).toBeInTheDocument();
    expect(screen.getByText(/Since 8:30\sAM, time from time\.now/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Clock out" })).toHaveAttribute(
      "aria-disabled",
      "false",
    );
    const sent = server.requests.find((request) => request.url.endsWith("/clock-in"));
    expect(sent?.headers.get("Idempotency-Key")).toMatch(/^[0-9a-f-]{36}$/);
  });

  it("says nothing was recorded while the time service is down, and when to try again", async () => {
    const user = userEvent.setup();
    renderApp(
      "/clock",
      clockServer({
        "POST /api/v1/me/clock-in": () =>
          problem(503, "time-source-unavailable", { "Retry-After": "30" }),
      }),
    );

    await user.click(await screen.findByRole("button", { name: "Clock in" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The time service cannot be reached, so nothing was recorded.",
    );
    expect(screen.queryByText(/never recorded twice/)).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: /^Try again in \d+ s$/ })).toHaveAttribute(
      "aria-disabled",
      "true",
    );
  });

  it("asks for another tap when no answer arrived, since it cannot record twice", async () => {
    const user = userEvent.setup();
    renderApp(
      "/clock",
      clockServer({
        "POST /api/v1/me/clock-in": () => Promise.reject(new TypeError("Failed to fetch")),
      }),
    );

    await user.click(await screen.findByRole("button", { name: "Clock in" }));

    expect(await screen.findByText(/never recorded twice/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Clock in" })).toHaveAttribute(
      "aria-disabled",
      "false",
    );
  });

  it("clocks out and tells the length of the shift", async () => {
    const user = userEvent.setup();
    renderApp(
      "/clock",
      clockServer({ "POST /api/v1/me/clock-out": () => json(200, closedShift) }, openShift),
    );

    expect(await screen.findByText(/^\d+:\d{2}:\d{2}$/)).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Clock out" }));

    expect(await screen.findByRole("status")).toHaveTextContent(
      /Clocked out at 5:02\sPM\. This shift: 8:32 h\./,
    );
    expect(await screen.findByRole("heading", { name: "Clocked out" })).toBeInTheDocument();
  });

  it("refuses a clock-out past the company's limit and says what happens next", async () => {
    const user = userEvent.setup();
    renderApp(
      "/clock",
      clockServer(
        { "POST /api/v1/me/clock-out": () => problem(409, "clock-out-past-limit") },
        openShift,
      ),
    );

    await user.click(await screen.findByRole("button", { name: "Clock out" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "the clock-out was not recorded. The shift is marked as missing a clock-out",
    );
    expect(screen.queryByText(/never recorded twice/)).not.toBeInTheDocument();
  });

  it("lists shifts that miss a clock-out, each with its history", async () => {
    renderApp(
      "/clock",
      fakeServer({
        "GET /auth/session": () => json(200, employeeSession),
        "GET /api/v1/me/status": () => json(200, statusOf(null, [flaggedShift])),
      }),
    );

    const section = await screen.findByRole("heading", { name: "Clock-outs missing" });
    const card = section.closest("div");
    expect(card).not.toBeNull();
    expect(screen.getByText(/Clocked in Dec 1, 2026, 8:30\sAM/)).toBeInTheDocument();
    expect(
      screen.getByRole("link", { name: "History of the shift on Dec 1, 2026" }),
    ).toHaveAttribute("href", `/shifts/${flaggedShift.shiftId}`);
  });

  it("says when a start was entered by hand rather than by a time service", async () => {
    const corrected = { ...openShift, clockIn: { ...clockIn, source: "manual", verified: false } };
    renderApp(
      "/clock",
      fakeServer({
        "GET /auth/session": () => json(200, employeeSession),
        "GET /api/v1/me/status": () => json(200, statusOf(corrected)),
      }),
    );

    expect(await screen.findByText(/^Since 8:30\sAM, entered by hand$/)).toBeInTheDocument();
    expect(screen.queryByText(/time from manual/)).not.toBeInTheDocument();
  });

  it("explains why someone without an employee record cannot clock", async () => {
    renderApp(
      "/clock",
      fakeServer({
        "GET /auth/session": () => json(200, employeeSession),
        "GET /api/v1/me/status": () => problem(403, "not-an-employee"),
      }),
    );

    const alert = await screen.findByRole("alert");
    expect(within(alert).getByText(/has no employee record/)).toBeInTheDocument();
  });
});

describe("the clock after a recorded tap", () => {
  it("stays busy until the new state has been read, so a second tap cannot hit the old one", async () => {
    const user = userEvent.setup();
    const reads: { release?: () => void } = {};
    let recordedIn = false;
    renderApp(
      "/clock",
      fakeServer({
        "GET /auth/antiforgery": antiforgeryTokens(),
        "GET /auth/session": () => json(200, employeeSession),
        "GET /api/v1/me/status": () =>
          recordedIn
            ? new Promise<Response>((resolve) => {
                reads.release = () => resolve(json(200, statusOf(openShift)));
              })
            : json(200, statusOf(null)),
        "POST /api/v1/me/clock-in": () => {
          recordedIn = true;
          return json(201, openShift);
        },
      }),
    );

    await user.click(await screen.findByRole("button", { name: "Clock in" }));

    expect(await screen.findByRole("button", { name: "Clocking in…" })).toHaveAttribute(
      "aria-disabled",
      "true",
    );
    await waitFor(() => expect(reads.release).toBeDefined());
    reads.release?.();
    expect(await screen.findByRole("button", { name: "Clock out" })).toHaveAttribute(
      "aria-disabled",
      "false",
    );
  });
});

describe("the clock's waiting time", () => {
  it("counts down to the moment the server allows another try", async () => {
    const user = userEvent.setup();
    renderApp(
      "/clock",
      clockServer({
        "POST /api/v1/me/clock-in": () => problem(429, "rate-limited", { "Retry-After": "1" }),
      }),
    );

    await user.click(await screen.findByRole("button", { name: "Clock in" }));

    expect(await screen.findByRole("button", { name: "Try again in 1 s" })).toHaveAttribute(
      "aria-disabled",
      "true",
    );
    await waitFor(
      () =>
        expect(screen.getByRole("button", { name: "Clock in" })).toHaveAttribute(
          "aria-disabled",
          "false",
        ),
      { timeout: 3000 },
    );
  });
});
