import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it } from "vitest";
import { adminTeams } from "../test/admin";
import {
  adminSession,
  antiforgeryTokens,
  fakeServer,
  json,
  problem,
  readBody,
  type Handler,
} from "../test/fakeServer";
import { renderApp } from "../test/renderApp";
import { setWideScreen } from "../test/screenWidth";
import { anna, kitchen, lea, teamPeople } from "../test/team";

const teams = [{ ...adminTeams[0], managers: [lea] }, adminTeams[1]];

function teamsServer(writes: Record<string, Handler> = {}) {
  return fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "GET /auth/session": () => json(200, adminSession),
    "GET /api/v1/teams": () => json(200, teams),
    "GET /api/v1/attendance/people": () => json(200, teamPeople),
    ...writes,
  });
}

function calls(server: ReturnType<typeof teamsServer>, method: string, path: string) {
  return server.requests.filter(
    (request) => request.method === method && new URL(request.url).pathname === path,
  );
}

async function bodyOf(request: Request | undefined) {
  expect(request).toBeDefined();
  return request === undefined ? {} : readBody(request);
}

async function expectFocusedNotice(text: string) {
  const notice = await screen.findByText(text);
  await waitFor(() => expect(notice.closest("output")).toHaveFocus());
}

describe("the teams page", () => {
  afterEach(() => {
    setWideScreen(false);
  });

  it("lists every team with its managers' names", async () => {
    renderApp("/admin/teams", teamsServer());

    expect(await screen.findByRole("heading", { name: "Kitchen", level: 2 })).toBeVisible();
    expect(screen.getByText("Managers: Lea Frei")).toBeVisible();
    expect(screen.getByText("Managers: No managers yet")).toBeVisible();
    expect(screen.getByRole("tab", { name: "Teams", current: "page" })).toBeVisible();
  });

  it("uses a table on wide screens", async () => {
    setWideScreen(true);
    renderApp("/admin/teams", teamsServer());

    const table = await screen.findByRole("table", { name: "Teams" });
    expect(
      within(table)
        .getAllByRole("columnheader")
        .map((cell) => cell.textContent),
    ).toEqual(["Team", "Managers", "Actions"]);
    expect(within(table).getByText("Lea Frei")).toBeVisible();
  });

  it("adds a team and says so", async () => {
    const user = userEvent.setup();
    const server = teamsServer({
      "POST /api/v1/teams": async (request) =>
        json(201, { id: "new", name: (await readBody(request)).name, managers: [], version: "t" }),
    });
    renderApp("/admin/teams", server);

    await user.click(await screen.findByRole("button", { name: "Add team" }));
    const dialog = await screen.findByRole("dialog", { name: "Add a team" });
    await user.type(within(dialog).getByRole("textbox", { name: "Name" }), "  Bar ");
    await user.click(within(dialog).getByRole("button", { name: "Save" }));

    await expectFocusedNotice("The team Bar was added.");
    expect(await bodyOf(calls(server, "POST", "/api/v1/teams")[0])).toEqual({ name: "Bar" });
    await waitFor(() => expect(calls(server, "GET", "/api/v1/teams").length).toBeGreaterThan(1));
  });

  it("puts a taken name on the name field", async () => {
    const user = userEvent.setup();
    renderApp(
      "/admin/teams",
      teamsServer({ "POST /api/v1/teams": () => problem(409, "team-name-taken") }),
    );

    await user.click(await screen.findByRole("button", { name: "Add team" }));
    const dialog = await screen.findByRole("dialog", { name: "Add a team" });
    await user.type(within(dialog).getByRole("textbox", { name: "Name" }), "Service");
    await user.click(within(dialog).getByRole("button", { name: "Save" }));

    const name = within(dialog).getByRole("textbox", { name: "Name" });
    await waitFor(() => expect(name).toHaveFocus());
    expect(name).toHaveAccessibleDescription("Another team has this name.");
  });

  it("renames with the team's version and explains a change made meanwhile", async () => {
    const user = userEvent.setup();
    const server = teamsServer({
      [`PATCH /api/v1/teams/${kitchen}`]: () => problem(412, "stale-version"),
    });
    renderApp("/admin/teams", server);

    await user.click(await screen.findByRole("button", { name: "Rename: Kitchen" }));
    const dialog = await screen.findByRole("dialog", { name: "Rename Kitchen" });
    const name = within(dialog).getByRole("textbox", { name: "Name" });
    await user.clear(name);
    await user.type(name, "Galley");
    await user.click(within(dialog).getByRole("button", { name: "Save" }));

    await expectFocusedNotice(
      "Someone changed this team since the page was loaded. The list now shows its current state; make your change again.",
    );
    expect(screen.queryByRole("dialog")).toBeNull();
    const [patch] = calls(server, "PATCH", `/api/v1/teams/${kitchen}`);
    expect(patch?.headers.get("If-Match")).toBe('"team-1"');
    expect(await bodyOf(patch)).toEqual({ name: "Galley" });
  });

  it("chooses managers among active employees", async () => {
    const user = userEvent.setup();
    const server = teamsServer({
      [`PUT /api/v1/teams/${kitchen}/managers`]: () => json(200, teams[0]),
    });
    renderApp("/admin/teams", server);

    await user.click(await screen.findByRole("button", { name: "Choose managers: Kitchen" }));
    const dialog = await screen.findByRole("dialog", { name: "Managers of Kitchen" });
    expect(within(dialog).getByText("Lea Frei, P-3")).toBeVisible();
    expect(within(dialog).getByRole("button", { name: "Show people" })).toBeVisible();
    await user.click(within(dialog).getByRole("combobox", { name: "Managers" }));
    const options = await screen.findAllByRole("option");
    expect(options.map((option) => option.textContent)).toEqual([
      "Anna Keller, P-1",
      "Ben Huber, P-2",
    ]);
    await user.click(screen.getByRole("option", { name: "Anna Keller, P-1" }));
    await user.click(within(dialog).getByRole("button", { name: "Save" }));

    await expectFocusedNotice("The managers of Kitchen are saved.");
    const [put] = calls(server, "PUT", `/api/v1/teams/${kitchen}/managers`);
    expect(put?.headers.get("If-Match")).toBe('"team-1"');
    expect(await bodyOf(put)).toEqual({ employeeIds: [lea, anna] });
  });

  it("saves nothing when the managers stay the same", async () => {
    const user = userEvent.setup();
    const server = teamsServer();
    renderApp("/admin/teams", server);

    await user.click(await screen.findByRole("button", { name: "Choose managers: Kitchen" }));
    const dialog = await screen.findByRole("dialog", { name: "Managers of Kitchen" });
    await user.click(within(dialog).getByRole("button", { name: "Save" }));

    await expectFocusedNotice("Nothing was changed.");
    expect(calls(server, "PUT", `/api/v1/teams/${kitchen}/managers`)).toHaveLength(0);
  });

  it("reloads the people when a chosen manager can no longer manage", async () => {
    const user = userEvent.setup();
    const server = teamsServer({
      [`PUT /api/v1/teams/${kitchen}/managers`]: () => problem(409, "employee-inactive"),
    });
    renderApp("/admin/teams", server);

    await user.click(await screen.findByRole("button", { name: "Choose managers: Kitchen" }));
    const dialog = await screen.findByRole("dialog", { name: "Managers of Kitchen" });
    await user.click(within(dialog).getByRole("combobox", { name: "Managers" }));
    await user.click(await screen.findByRole("option", { name: "Ben Huber, P-2" }));
    await user.click(within(dialog).getByRole("button", { name: "Save" }));

    expect(
      await within(dialog).findByText(
        "Someone you chose was deactivated or no longer exists, so nothing was saved. The list now shows who can manage; check the choice and save again.",
      ),
    ).toBeVisible();
    await waitFor(() =>
      expect(calls(server, "GET", "/api/v1/attendance/people").length).toBeGreaterThan(1),
    );
    expect(screen.getByRole("dialog", { name: "Managers of Kitchen" })).toBeVisible();
  });
});
