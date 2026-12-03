import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { addDays } from "../format/calendar";
import { employeeSession, fakeServer, json } from "../test/fakeServer";
import { cardOf } from "../test/cards";
import { renderApp } from "../test/renderApp";
import { setWideScreen } from "../test/screenWidth";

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

function unfinished(day: string, status: string, id: string) {
  return {
    ...corrected,
    shiftId: `0b9f4f9e-0000-4000-8000-0000000000${id}`,
    status,
    workDate: day,
    clockIn: at(`${day}T07:00:00Z`),
    clockOut: null,
    durationSeconds: null,
    manual: false,
    corrected: false,
  };
}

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

  it("switches from a week to the month's calendar", async () => {
    const user = userEvent.setup();
    const server = sheetServer();
    renderApp("/timesheet?view=week&date=2026-12-02", server);

    await user.click(await screen.findByRole("button", { name: "Month" }));

    expect(await screen.findByRole("table", { name: "December 2026" })).toBeInTheDocument();
    await waitFor(() => expect(asked(server)).toContain("?from=2026-12-01&to=2026-12-31"));
  });

  it("opens on this month's calendar, with today chosen and marked", async () => {
    vi.useFakeTimers({ toFake: ["Date"], now: new Date("2026-12-09T10:00:00Z") });
    try {
      const server = sheetServer();
      renderApp("/timesheet", server);

      const grid = await screen.findByRole("table", { name: "December 2026" });
      expect(asked(server)).toEqual(["?from=2026-12-01&to=2026-12-31"]);
      expect(
        within(grid)
          .getAllByRole("columnheader")
          .map((header) => header.textContent),
      ).toEqual(["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"]);
      expect(within(grid).getAllByRole("button")).toHaveLength(31);
      const firstRow = within(grid).getAllByRole("row")[1];
      expect(firstRow?.querySelectorAll("td")[0]?.textContent).toBe("");
      const today = within(grid).getByRole("button", { name: "Wednesday, December 9" });
      expect(today).toHaveAttribute("aria-current", "date");
      expect(today).toHaveAttribute("aria-pressed", "true");
      expect(today).toHaveAttribute("tabindex", "0");
      expect(within(grid).getByRole("button", { name: "Thursday, December 10" })).toHaveAttribute(
        "tabindex",
        "-1",
      );
      const chosen = within(
        cardOf(screen.getByRole("heading", { name: "Wednesday, December 9", level: 3 })),
      );
      expect(chosen.getByText("No shifts.")).toBeInTheDocument();
    } finally {
      vi.useRealTimers();
    }
  });

  it("shows each day's time in its cell and the chosen day's shifts below, without asking again", async () => {
    const user = userEvent.setup();
    const server = sheetServer();
    const { router } = renderApp("/timesheet?date=2026-12-09", server);

    const grid = await screen.findByRole("table", { name: "December 2026" });
    const first = within(grid).getByRole("button", { name: "Tuesday, December 1, 8:30 h" });
    expect(within(first).getByText("8:30 h")).toBeInTheDocument();
    await user.click(first);

    await waitFor(() => expect(router.state.location.search).toBe("?view=month&date=2026-12-01"));
    expect(first).toHaveAttribute("aria-pressed", "true");
    const day = within(
      cardOf(screen.getByRole("heading", { name: "Tuesday, December 1", level: 3 })),
    );
    expect(day.getByText("Added by hand")).toBeInTheDocument();
    expect(
      day.getByRole("link", { name: /^History of the shift on Tuesday, December 1/ }),
    ).toHaveAttribute("href", `/shifts/${corrected.shiftId}`);
    expect(screen.queryByText("Voided shifts are listed but not counted.")).toBeNull();

    await user.click(within(grid).getByRole("button", { name: "Wednesday, December 2, Voided" }));

    expect(
      await screen.findByText("Voided shifts are listed but not counted."),
    ).toBeInTheDocument();
    expect(asked(server)).toEqual(["?from=2026-12-01&to=2026-12-31"]);
  });

  it("marks a day with a missing clock-out or an open shift, in its name too", async () => {
    const server = fakeServer({
      "GET /auth/session": () => json(200, employeeSession),
      "GET /api/v1/me/timesheet": () =>
        json(200, {
          from: "2026-12-01",
          to: "2026-12-31",
          timeZone: zurich,
          totalSeconds: 0,
          days: [
            {
              date: "2026-12-07",
              shifts: [unfinished("2026-12-07", "MissingClockOut", "21")],
              totalSeconds: 0,
            },
            {
              date: "2026-12-08",
              shifts: [unfinished("2026-12-08", "Open", "22")],
              totalSeconds: 0,
            },
          ],
        }),
    });
    renderApp("/timesheet?date=2026-12-09", server);

    const grid = await screen.findByRole("table", { name: "December 2026" });
    expect(
      within(grid).getByRole("button", { name: "Monday, December 7, Clock-out missing" }),
    ).toBeInTheDocument();
    expect(
      within(grid).getByRole("button", { name: "Tuesday, December 8, Open" }),
    ).toBeInTheDocument();
  });

  it("moves through the month with the arrow keys, and chooses with Enter", async () => {
    const user = userEvent.setup();
    const server = sheetServer();
    const { router } = renderApp("/timesheet?date=2026-12-09", server);
    const grid = await screen.findByRole("table", { name: "December 2026" });
    const button = (name: string) => within(grid).getByRole("button", { name });

    await user.click(button("Wednesday, December 9"));
    await waitFor(() => expect(router.state.location.search).toBe("?view=month&date=2026-12-09"));
    await user.keyboard("{ArrowRight}");
    expect(button("Thursday, December 10")).toHaveFocus();
    await user.keyboard("{ArrowDown}");
    expect(button("Thursday, December 17")).toHaveFocus();
    await user.keyboard("{Home}");
    expect(button("Monday, December 14")).toHaveFocus();
    await user.keyboard("{End}");
    expect(button("Sunday, December 20")).toHaveFocus();
    await user.keyboard("{ArrowDown}{ArrowDown}");
    expect(button("Thursday, December 31")).toHaveFocus();
    expect(button("Thursday, December 31")).toHaveAttribute("tabindex", "0");
    expect(router.state.location.search).toBe("?view=month&date=2026-12-09");

    await user.keyboard("{Enter}");

    await waitFor(() => expect(router.state.location.search).toBe("?view=month&date=2026-12-31"));
    expect(button("Thursday, December 31")).toHaveAttribute("aria-pressed", "true");
    expect(button("Wednesday, December 9")).toHaveAttribute("tabindex", "-1");
  });

  it("enters on the chosen day, stays inside the month, lets modified keys through and chooses with Space", async () => {
    const user = userEvent.setup();
    const server = sheetServer();
    const { router } = renderApp("/timesheet?date=2026-12-03", server);
    const grid = await screen.findByRole("table", { name: "December 2026" });
    const button = (name: string) => within(grid).getByRole("button", { name });
    const first = button("Tuesday, December 1, 8:30 h");

    screen.getByRole("button", { name: "Later" }).focus();
    await user.tab();

    expect(button("Thursday, December 3")).toHaveFocus();
    await user.keyboard("{ArrowLeft}{ArrowLeft}{ArrowLeft}{ArrowUp}");
    expect(first).toHaveFocus();
    await user.keyboard("{Alt>}{ArrowRight}{/Alt}{Control>}{End}{/Control}");
    expect(first).toHaveFocus();
    expect(first).toHaveAttribute("tabindex", "0");

    await user.tab();

    expect(grid.contains(document.activeElement)).toBe(false);
    expect(button("Thursday, December 3")).toHaveAttribute("tabindex", "0");
    expect(first).toHaveAttribute("tabindex", "-1");

    await user.click(button("Wednesday, December 2, Voided"));
    await user.keyboard("{ArrowLeft}");
    expect(first).toHaveFocus();
    await user.keyboard(" ");

    await waitFor(() => expect(router.state.location.search).toBe("?view=month&date=2026-12-01"));
    expect(first).toHaveAttribute("aria-pressed", "true");
  });

  it("draws the same calendar on a wide screen", async () => {
    setWideScreen(true);
    const server = sheetServer();
    renderApp("/timesheet?date=2026-12-09", server);

    const grid = await screen.findByRole("table", { name: "December 2026" });
    expect(within(grid).getAllByRole("button")).toHaveLength(31);
    expect(
      within(grid).getByRole("button", { name: "Tuesday, December 1, 8:30 h" }),
    ).toBeInTheDocument();
  });

  it("falls back to this month when the address holds no valid period", async () => {
    const server = sheetServer();
    renderApp("/timesheet?view=year&date=2026-13-01", server);

    await waitFor(() => expect(asked(server)).toHaveLength(1));
    const [from, to] = [...new URLSearchParams(asked(server)[0]).values()];
    expect(from?.endsWith("-01")).toBe(true);
    expect(addDays(to ?? "", 1).endsWith("-01")).toBe(true);
    expect(to?.slice(0, 7)).toBe(from?.slice(0, 7));
  });
});
