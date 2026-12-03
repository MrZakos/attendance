import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { fakeServer, json, managerSession } from "../test/fakeServer";
import { cardOf } from "../test/cards";
import { renderApp } from "../test/renderApp";
import { anna, ben, kitchen, lea, service, teamPeople, zurichTime } from "../test/team";

function present(employeeId: string, start: string) {
  const person = teamPeople.people.find((entry) => entry.employeeId === employeeId);
  return {
    employeeId,
    personnelNumber: person?.personnelNumber ?? "",
    displayName: person?.displayName ?? null,
    teamId: person?.teamId ?? null,
    shift: {
      shiftId: `0b9f4f9e-0000-4000-8000-${employeeId.slice(-12)}`,
      status: "Open",
      workDate: "2026-12-03",
      clockIn: zurichTime(start),
      clockOut: null,
      durationSeconds: null,
      manual: false,
      corrected: false,
      version: "1",
    },
  };
}

function presenceServer(people = teamPeople) {
  return fakeServer({
    "GET /auth/session": () => json(200, managerSession),
    "GET /api/v1/attendance/people": () => json(200, people),
    "GET /api/v1/attendance/presence": (request) => {
      const team = new URL(request.url).searchParams.get("teamId");
      const everyone = [
        present(anna, "2026-12-03T07:00:00Z"),
        present(ben, "2026-12-03T07:15:00Z"),
        present(lea, "2026-12-03T08:00:00Z"),
      ];
      return json(200, {
        people: everyone.filter((item) => team === null || item.teamId === team),
        timeZone: "Europe/Zurich",
      });
    },
  });
}

describe("Presence", () => {
  it("shows who is clocked in now, with their team and since when", async () => {
    renderApp("/team/presence", presenceServer());

    expect(await screen.findByRole("heading", { name: "Present now", level: 1 })).toBeVisible();
    expect(await screen.findByText("3 people clocked in")).toBeVisible();
    const shown = within(cardOf(screen.getByRole("heading", { name: "Anna Keller" })));
    expect(shown.getByText("P-1 · Kitchen")).toBeVisible();
    expect(shown.getByText(/^Since 8:00\sAM$/)).toBeVisible();
    expect(
      shown.getByRole("link", { name: /^History of the shift of Anna Keller since 8:00\sAM$/ }),
    ).toHaveAttribute("href", "/shifts/0b9f4f9e-0000-4000-8000-0000000000e1");
    expect(screen.getByText(/updated every minute\. Times in Europe\/Zurich\.$/)).toBeVisible();
  });

  it("narrows to one team, kept in the address", async () => {
    const server = presenceServer();
    const { router } = renderApp("/team/presence", server);
    await screen.findByText("3 people clocked in");

    await userEvent.selectOptions(screen.getByLabelText("Team"), service);

    expect(await screen.findByText("1 person clocked in")).toBeVisible();
    expect(router.state.location.search).toBe(`?team=${service}`);
    const last = server.requests.findLast((request) => request.url.includes("/presence"));
    expect(new URL(last?.url ?? testUrl).searchParams.get("teamId")).toBe(service);
  });

  it("comes back from a shift's history with the team still chosen", async () => {
    const server = presenceServer();
    server.routes["GET /api/v1/attendance/shifts/0b9f4f9e-0000-4000-8000-0000000000e3/history"] =
      () =>
        json(200, {
          shift: present(lea, "2026-12-03T08:00:00Z").shift,
          punches: [],
          corrections: [],
        });
    const { router } = renderApp(`/team/presence?team=${service}`, server);

    await userEvent.click(
      await screen.findByRole("link", { name: /^History of the shift of Lea Frei since / }),
    );
    await userEvent.click(await screen.findByRole("link", { name: "To the team" }));

    await waitFor(() => {
      expect(router.state.location.pathname).toBe("/team/presence");
    });
    expect(router.state.location.search).toBe(`?team=${service}`);
  });

  it("offers no team filter to a manager of one team", async () => {
    renderApp(
      "/team/presence",
      presenceServer({ teams: [{ id: kitchen, name: "Kitchen" }], people: teamPeople.people }),
    );

    await screen.findByText("3 people clocked in");
    expect(screen.queryByLabelText("Team")).not.toBeInTheDocument();
  });

  it("ignores a team outside the manager's reach in the address", async () => {
    const server = presenceServer();
    renderApp("/team/presence?team=not-a-team", server);

    await screen.findByText("3 people clocked in");
    await waitFor(() => {
      const asked = server.requests.filter((request) => request.url.includes("/presence"));
      expect(asked.every((request) => !request.url.includes("teamId"))).toBe(true);
    });
  });
});

const testUrl = "http://localhost:3000/";
