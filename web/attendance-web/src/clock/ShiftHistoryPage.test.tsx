import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { employeeSession, fakeServer, json, problem } from "../test/fakeServer";
import { renderApp } from "../test/renderApp";

const zurich = "Europe/Zurich";

const at = (utc: string, source = "time.now") => ({
  local: utc,
  utc,
  timeZone: zurich,
  source,
  verified: true,
});

const history = {
  shift: {
    shiftId: "0b9f4f9e-0000-4000-8000-000000000021",
    status: "Closed",
    workDate: "2026-12-01",
    clockIn: at("2026-12-01T07:00:00Z"),
    clockOut: at("2026-12-01T16:00:00Z", "time.foo"),
    durationSeconds: 32400,
    manual: false,
    corrected: true,
    version: "3",
  },
  punches: [
    { kind: "In", at: at("2026-12-01T07:30:00Z") },
    { kind: "Out", at: at("2026-12-01T16:00:00Z", "time.foo") },
  ],
  corrections: [
    {
      kind: "Corrected",
      before: { start: "2026-12-01T08:30:00+01:00", end: "2026-12-01T17:00:00+01:00" },
      after: { start: "2026-12-01T08:00:00+01:00", end: "2026-12-01T17:00:00+01:00" },
      reason: "Forgot to clock in at the gate",
      actorUserId: "6f1c2c6e-2a4b-4f5e-9a51-0e7d3b9b1a90",
      actorName: "Demo manager",
      at: "2026-12-01T17:15:00Z",
    },
  ],
};

describe("a shift's history", () => {
  it("shows the clock events and every change, with who made it and why", async () => {
    renderApp(
      `/shifts/${history.shift.shiftId}`,
      fakeServer({
        "GET /auth/session": () => json(200, employeeSession),
        [`GET /api/v1/attendance/shifts/${history.shift.shiftId}/history`]: () =>
          json(200, history),
      }),
    );

    expect(
      await screen.findByRole("heading", { name: "Shift on Tuesday, December 1, 2026" }),
    ).toBeInTheDocument();
    expect(screen.getByText(/^8:00\sAM – 5:00\sPM$/)).toBeInTheDocument();
    expect(screen.getByText("9:00 h")).toBeInTheDocument();
    expect(screen.getByText(/8:30\sAM, time from time\.now/)).toBeInTheDocument();
    expect(screen.getByText(/5:00\sPM, time from time\.foo/)).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "Corrected", level: 3 })).toBeInTheDocument();
    expect(screen.getByText(/by Demo manager$/)).toBeInTheDocument();
    expect(screen.getByText("Reason: Forgot to clock in at the gate")).toBeInTheDocument();
    expect(screen.getByText(/^Before: Dec 1, 2026, 8:30\sAM – 5:00\sPM$/)).toBeInTheDocument();
    expect(screen.getByText(/^After: Dec 1, 2026, 8:00\sAM – 5:00\sPM$/)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "To the timesheet" })).toHaveAttribute(
      "href",
      "/timesheet?view=month&date=2026-12-01",
    );
  });

  it("reads an open shift's start as running until now, and marks a void", async () => {
    const corrections = [
      {
        ...history.corrections[0],
        before: { start: "2026-12-01T08:30:00+01:00", end: null, status: "Open" },
        after: { start: "2026-12-01T08:00:00+01:00", end: null, status: "Open" },
      },
      {
        ...history.corrections[0],
        kind: "Voided",
        before: { start: "2026-12-01T08:00:00+01:00", end: null, status: "Open" },
        after: { start: "2026-12-01T08:00:00+01:00", end: null, status: "Voided" },
        at: "2026-12-01T18:00:00Z",
      },
    ];
    renderApp(
      `/shifts/${history.shift.shiftId}`,
      fakeServer({
        "GET /auth/session": () => json(200, employeeSession),
        [`GET /api/v1/attendance/shifts/${history.shift.shiftId}/history`]: () =>
          json(200, { ...history, corrections }),
      }),
    );

    expect(await screen.findByText(/^Before: Dec 1, 2026, 8:30\sAM – now$/)).toBeInTheDocument();
    expect(
      screen.getByText(/^After: Dec 1, 2026, 8:00\sAM – no clock-out, voided$/),
    ).toBeInTheDocument();
  });

  it("is not shown for someone else's shift", async () => {
    renderApp(
      "/shifts/0b9f4f9e-0000-4000-8000-000000000099",
      fakeServer({
        "GET /auth/session": () => json(200, employeeSession),
        "GET /api/v1/attendance/shifts/0b9f4f9e-0000-4000-8000-000000000099/history": () =>
          problem(404, "not-found"),
      }),
    );

    expect(await screen.findByRole("alert")).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: /^Shift on/ })).not.toBeInTheDocument();
  });
});
