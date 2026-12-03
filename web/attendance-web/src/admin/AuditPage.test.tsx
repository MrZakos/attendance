import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it } from "vitest";
import { adminTeams, annaEmployee } from "../test/admin";
import { adminSession, fakeServer, json } from "../test/fakeServer";
import { renderApp } from "../test/renderApp";
import { setWideScreen } from "../test/screenWidth";

const shiftId = "0b9f4f9e-0000-4000-8000-000000000021";
const anna = `user:${"a1".repeat(16)}`;
const operator = `operator:${"b2".repeat(16)}`;
const stranger = `user:${"c3".repeat(16)}`;

function event(
  id: number,
  at: string,
  actor: string,
  actorName: string | null,
  action: string,
  entity: string,
  data: unknown = {},
) {
  return {
    id: `9d1e0000-0000-4000-8000-${String(id).padStart(12, "0")}`,
    at,
    actor,
    actorName,
    action,
    entity,
    data,
    correlationId: null,
  };
}

const events = [
  event(
    1,
    "2026-11-30T07:00:00Z",
    anna,
    "Anna Keller",
    "clock.in",
    `Shift/${shiftId.replaceAll("-", "")}`,
  ),
  event(
    2,
    "2026-11-30T06:00:00Z",
    operator,
    null,
    "company.created",
    `Company/${"d4".repeat(16)}`,
    {
      Code: "demo",
    },
  ),
  event(
    3,
    "2026-11-30T05:00:00Z",
    "system:missing-clock-out-sweep",
    null,
    "shift.flagged",
    `Shift/${"e5".repeat(16)}`,
  ),
  event(4, "2026-11-30T04:00:00Z", stranger, null, "probe.order", "Probe/x", {
    Name: "Kitchen",
    ReceivedAt: "2026-11-30T06:15:00Z",
  }),
  event(
    6,
    "2026-11-30T02:00:00Z",
    `user:${"a7".repeat(16)}`,
    "Demo admin",
    "employee.renamed",
    `Employee/${annaEmployee.id.replaceAll("-", "")}`,
  ),
];

const later = event(
  5,
  "2026-11-30T03:00:00Z",
  anna,
  "Anna Keller",
  "team.created",
  `Team/${"f6".repeat(16)}`,
  {
    Name: "Bar",
  },
);

const dayPath = "/admin/audit?view=day&date=2026-11-30";

function auditServer() {
  return fakeServer({
    "GET /auth/session": () => json(200, adminSession),
    "GET /api/v1/audit-events": (request) => {
      const query = new URL(request.url).searchParams;
      const action = query.get("action");
      const actor = query.get("actor");
      if (query.get("after") === "cursor-1") {
        return json(200, { items: [later], next: null });
      }

      const items = events.filter(
        (item) =>
          (action === null || item.action === action) && (actor === null || item.actor === actor),
      );
      return json(200, { items, next: action === null && actor === null ? "cursor-1" : null });
    },
    "GET /api/v1/teams": () => json(200, adminTeams),
    [`GET /api/v1/employees/${annaEmployee.id}`]: () => json(200, annaEmployee),
    [`GET /api/v1/attendance/shifts/${shiftId}/history`]: () =>
      json(200, {
        shift: {
          shiftId,
          status: "Open",
          workDate: "2026-11-30",
          clockIn: {
            local: "2026-11-30T07:00:00Z",
            utc: "2026-11-30T07:00:00Z",
            timeZone: "Europe/Zurich",
            source: "time.now",
            verified: true,
          },
          clockOut: null,
          durationSeconds: null,
          manual: false,
          corrected: false,
          version: "1",
        },
        punches: [],
        corrections: [],
      }),
  });
}

function auditQueries(server: ReturnType<typeof auditServer>) {
  return server.requests
    .filter((request) => new URL(request.url).pathname === "/api/v1/audit-events")
    .map((request) => new URL(request.url).searchParams);
}

describe("the audit log", () => {
  afterEach(() => {
    setWideScreen(false);
  });

  it("names who did what, in words, for the chosen day", async () => {
    const server = auditServer();
    renderApp(dayPath, server);

    expect(await screen.findByRole("heading", { name: "Clocked in", level: 3 })).toBeVisible();
    expect(screen.getByRole("heading", { name: "Company created" })).toBeVisible();
    expect(
      screen.getByRole("heading", { name: "Shift marked as missing its clock-out" }),
    ).toBeVisible();
    expect(screen.getByRole("heading", { name: "probe.order" })).toBeVisible();
    expect(screen.getByText("Anna Keller")).toBeVisible();
    expect(screen.getByText("Platform operator")).toBeVisible();
    expect(screen.getByText("Missing clock-out check")).toBeVisible();
    expect(screen.getByText("Unknown account")).toBeVisible();
    expect(screen.getAllByText(/8:00\sAM/)[0]).toBeVisible();
    expect(screen.getAllByRole("button", { name: /^Only this person/ })).toHaveLength(4);
    expect(screen.getAllByRole("link", { name: "Shift history" })[0]).toHaveAttribute(
      "href",
      `/shifts/${shiftId}`,
    );
    expect(screen.getByText("Kitchen")).toBeInTheDocument();
    expect(screen.getByText(/^Nov 30, 2026, 7:15\sAM$/)).toBeInTheDocument();
    expect(screen.getByText("Times in Europe/Zurich.")).toBeVisible();
    const [query] = auditQueries(server);
    expect(query?.get("from")).toBe("2026-11-30");
    expect(query?.get("to")).toBe("2026-11-30");
    expect(query?.has("action")).toBe(false);
  });

  it("filters by an action and keeps the filter in the address", async () => {
    const user = userEvent.setup();
    const server = auditServer();
    const { router } = renderApp(dayPath, server);

    await user.selectOptions(await screen.findByRole("combobox", { name: "Action" }), "Clocked in");

    await waitFor(() => expect(auditQueries(server).at(-1)?.get("action")).toBe("clock.in"));
    expect(router.state.location.search).toContain("action=clock.in");
    await waitFor(() =>
      expect(screen.queryByRole("heading", { name: "Company created" })).toBeNull(),
    );
  });

  it("shows only one person's entries until everyone is asked for again", async () => {
    const user = userEvent.setup();
    const server = auditServer();
    renderApp(dayPath, server);

    await user.click(await screen.findByRole("button", { name: "Only this person: Anna Keller" }));

    expect(await screen.findByText("Only entries by Anna Keller.")).toBeVisible();
    expect(auditQueries(server).at(-1)?.get("actor")).toBe(anna);
    expect(screen.queryByRole("button", { name: /^Only this person/ })).toBeNull();

    await user.click(screen.getByRole("button", { name: "Show everyone" }));

    await waitFor(() => expect(auditQueries(server).at(-1)?.has("actor")).toBe(false));
    expect(await screen.findByRole("heading", { name: "Company created" })).toBeVisible();
  });

  it("opens a shift's history and leads back to the same view", async () => {
    const user = userEvent.setup();
    renderApp(`${dayPath}&action=clock.in`, auditServer());

    await user.click(await screen.findByRole("link", { name: "Shift history" }));

    const back = await screen.findByRole("link", { name: "To the audit log" });
    expect(back).toHaveAttribute("href", `${dayPath}&action=clock.in`);
  });

  it("opens an employee's page and leads back to the log", async () => {
    const user = userEvent.setup();
    renderApp(dayPath, auditServer());

    await user.click(await screen.findByRole("link", { name: "Employee page" }));

    expect(await screen.findByRole("heading", { name: "Anna Keller", level: 1 })).toBeVisible();
    expect(screen.getByRole("link", { name: "Back to the audit log" })).toHaveAttribute(
      "href",
      dayPath,
    );
  });

  it("loads the next page and moves the focus to its first entry", async () => {
    const user = userEvent.setup();
    renderApp(dayPath, auditServer());

    await user.click(await screen.findByRole("button", { name: "Load more" }));

    const added = await screen.findByRole("heading", { name: "Team added" });
    await waitFor(() => expect(added.closest(".MuiCard-root")).toHaveFocus());
    expect(screen.queryByRole("button", { name: "Load more" })).toBeNull();
  });

  it("uses a table on wide screens", async () => {
    setWideScreen(true);
    renderApp(dayPath, auditServer());

    const table = await screen.findByRole("table", { name: "Audit log" });
    const headers = within(table)
      .getAllByRole("columnheader")
      .map((cell) => cell.textContent);
    expect(headers).toEqual(["Time", "Action", "Who", "Concerns", "Details"]);
    expect(within(table).getByText("Clocked in")).toBeVisible();
  });
});
