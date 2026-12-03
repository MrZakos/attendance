import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { employeeSession, fakeServer, json } from "../test/fakeServer";
import { renderApp } from "../test/renderApp";

const zurich = "Europe/Zurich";

const at = (utc: string) => ({
  local: utc,
  utc,
  timeZone: zurich,
  source: "time.now",
  verified: true,
});

const corrected = {
  shiftId: "0b9f4f9e-0000-4000-8000-000000000011",
  status: "Closed",
  workDate: "2026-12-01",
  clockIn: at("2026-12-01T07:30:00Z"),
  clockOut: at("2026-12-01T16:00:00Z"),
  durationSeconds: 30600,
  manual: true,
  corrected: true,
  version: "3",
};

const voided = {
  ...corrected,
  shiftId: "0b9f4f9e-0000-4000-8000-000000000012",
  status: "Voided",
  workDate: "2026-12-02",
  durationSeconds: null,
  manual: false,
  corrected: false,
};

function sheetServer() {
  return fakeServer({
    "GET /auth/session": () => json(200, employeeSession),
    "GET /api/v1/me/timesheet": (request) => {
      const query = new URL(request.url).searchParams;
      const days = [
        { date: "2026-12-01", shifts: [corrected], totalSeconds: 30600 },
        { date: "2026-12-02", shifts: [voided], totalSeconds: 0 },
      ].filter(
        (day) => day.date >= (query.get("from") ?? "") && day.date <= (query.get("to") ?? ""),
      );
      return json(200, {
        from: query.get("from"),
        to: query.get("to"),
        timeZone: zurich,
        days,
        totalSeconds: days.reduce((sum, day) => sum + day.totalSeconds, 0),
      });
    },
  });
}

function cardOf(heading: HTMLElement): HTMLElement {
  const card = heading.closest<HTMLElement>(".MuiCard-root");
  if (card === null) {
    throw new Error("The heading is not in a card.");
  }

  return card;
}

function asked(server: ReturnType<typeof sheetServer>) {
  return server.requests
    .filter((request) => request.url.includes("/api/v1/me/timesheet"))
    .map((request) => new URL(request.url).search);
}

describe("the timesheet", () => {
  it("shows a week from Monday, its total, every day and each shift's marks", async () => {
    const server = sheetServer();
    renderApp("/timesheet?view=week&date=2026-12-02", server);

    expect(
      await screen.findByRole("heading", { name: /^Nov 30\s–\sDec 6, 2026$/ }),
    ).toBeInTheDocument();
    expect(asked(server)).toEqual(["?from=2026-11-30&to=2026-12-06"]);
    expect(
      within(cardOf(await screen.findByText("Total"))).getByText("8:30 h"),
    ).toBeInTheDocument();
    expect(screen.getAllByRole("heading", { level: 3 })).toHaveLength(7);
    const day = within(cardOf(screen.getByRole("heading", { name: "Tuesday, December 1" })));
    expect(day.getByText(/8:30\sAM – 5:00\sPM/)).toBeInTheDocument();
    expect(day.getByText("Added by hand")).toBeInTheDocument();
    expect(day.getByText("Corrected")).toBeInTheDocument();
    expect(
      day.getByRole("link", { name: /^History of the shift on Tuesday, December 1/ }),
    ).toHaveAttribute("href", `/shifts/${corrected.shiftId}`);
    expect(screen.getByText("Voided")).toBeInTheDocument();
    expect(screen.getByText("Voided shifts are listed but not counted.")).toBeInTheDocument();
  });

  it("moves to the next week and back to today's", async () => {
    const user = userEvent.setup();
    const server = sheetServer();
    const { router } = renderApp("/timesheet?view=week&date=2026-12-02", server);

    await user.click(await screen.findByRole("button", { name: "Later" }));

    await waitFor(() => expect(router.state.location.search).toBe("?view=week&date=2026-12-09"));
    await waitFor(() => expect(asked(server)).toContain("?from=2026-12-07&to=2026-12-13"));
    expect(await screen.findAllByText("No shifts.")).not.toHaveLength(0);
  });

  it("shows a month with only the days that have shifts", async () => {
    const user = userEvent.setup();
    const server = sheetServer();
    renderApp("/timesheet?view=week&date=2026-12-02", server);

    await user.click(await screen.findByRole("button", { name: "Month" }));

    expect(await screen.findByRole("heading", { name: "December 2026" })).toBeInTheDocument();
    await waitFor(() => expect(asked(server)).toContain("?from=2026-12-01&to=2026-12-31"));
    await waitFor(() => expect(screen.getAllByRole("heading", { level: 3 })).toHaveLength(2));
  });

  it("falls back to this week when the address holds no valid period", async () => {
    const server = sheetServer();
    renderApp("/timesheet?view=year&date=2026-13-01", server);

    await waitFor(() => expect(asked(server)).toHaveLength(1));
    const [from, to] = [...new URLSearchParams(asked(server)[0]).values()];
    expect(new Date(`${from ?? ""}T00:00:00Z`).getUTCDay()).toBe(1);
    expect(new Date(`${to ?? ""}T00:00:00Z`).getUTCDay()).toBe(0);
  });
});
