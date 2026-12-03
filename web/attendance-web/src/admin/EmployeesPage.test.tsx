import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import {
  adminTeams,
  annaEmployee,
  benEmployee,
  employeePage,
  formerEmployee,
  type TestEmployee,
} from "../test/admin";
import { cardOf } from "../test/cards";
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
import { kitchen } from "../test/team";

const added = {
  employeeId: "5e0c1b7d-0000-4000-8000-0000000000e9",
  personnelNumber: "P-9",
  displayName: "Mia Brunner",
  signInName: "mia@demo",
  activationCode: "K7QF-2M9X-RT4P",
  activationCodeExpiresAt: "2026-12-10T16:00:00Z",
};

function employeesServer(
  employees: readonly TestEmployee[] = [annaEmployee, benEmployee, formerEmployee],
  writes: Record<string, Handler> = {},
) {
  return fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "GET /auth/session": () => json(200, adminSession),
    "GET /api/v1/teams": () => json(200, adminTeams),
    "GET /api/v1/employees": (request) => {
      const query = new URL(request.url).searchParams;
      const team = query.get("teamId");
      const status = query.get("status");
      return json(
        200,
        employeePage(
          employees.filter(
            (employee) =>
              (team === null || employee.teamId === team) &&
              (status === null || employee.status === status),
          ),
        ),
      );
    },
    ...writes,
  });
}

async function openAddDialog(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole("button", { name: "Add employee" }));
  return screen.findByRole("dialog", { name: "Add an employee" });
}

async function fillIn(
  user: ReturnType<typeof userEvent.setup>,
  dialog: HTMLElement,
  values: { personnelNumber: string; displayName: string; localName: string },
) {
  await user.type(
    within(dialog).getByRole("textbox", { name: /Personnel number/ }),
    values.personnelNumber,
  );
  await user.type(within(dialog).getByRole("textbox", { name: /^Name/ }), values.displayName);
  await user.type(within(dialog).getByRole("textbox", { name: /Sign-in name/ }), values.localName);
}

describe("the employee list", () => {
  it("shows everyone in a table with their team and marks on wide screens", async () => {
    setWideScreen(true);
    renderApp("/admin/employees", employeesServer());

    const table = await screen.findByRole("table", { name: "Employees" });
    const rows = within(table).getAllByRole("row");
    expect(rows).toHaveLength(4);
    expect(rows[1]).toHaveTextContent("Anna KellerP-1anna@demoKitchenActive");
    expect(rows[2]).toHaveTextContent("Ben HuberP-2ben@demoNo teamActiveNot activated yet");
    expect(rows[3]).toHaveTextContent(
      "Old HandP-4old@demoKitchenInactiveAccount and record differ",
    );
    expect(within(table).getByRole("link", { name: "Anna Keller" })).toHaveAttribute(
      "href",
      `/admin/employees/${annaEmployee.id}`,
    );
  });

  it("shows cards on phones", async () => {
    renderApp("/admin/employees", employeesServer());

    const card = cardOf(await screen.findByRole("link", { name: "Ben Huber" }));
    expect(card).toHaveTextContent("P-2 · No team");
    expect(card).toHaveTextContent("Not activated yet");
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
  });

  it("filters by team and status, keeping both in the address", async () => {
    const user = userEvent.setup();
    const server = employeesServer();
    const { router } = renderApp("/admin/employees", server);

    await screen.findByRole("link", { name: "Ben Huber" });
    await user.selectOptions(screen.getByRole("combobox", { name: "Team" }), "Kitchen");
    await user.selectOptions(screen.getByRole("combobox", { name: "Status" }), "Inactive");

    await waitFor(() => expect(screen.queryByRole("link", { name: "Anna Keller" })).toBeNull());
    expect(screen.getByRole("link", { name: "Old Hand" })).toBeVisible();
    expect(router.state.location.search).toBe(`?team=${kitchen}&status=Inactive`);
    const last = server.requests.findLast((request) => request.url.includes("/api/v1/employees"));
    expect(new URL(last?.url ?? "").searchParams.toString()).toBe(
      `teamId=${kitchen}&status=Inactive`,
    );
  });

  it("says so when no one matches", async () => {
    renderApp("/admin/employees?status=Inactive", employeesServer([annaEmployee]));

    expect(await screen.findByText("No employees match these filters.")).toBeVisible();
  });

  it("loads the next page after the last personnel number and focuses the first new person", async () => {
    const user = userEvent.setup();
    const server = fakeServer({
      "GET /auth/session": () => json(200, adminSession),
      "GET /api/v1/teams": () => json(200, adminTeams),
      "GET /api/v1/employees": (request) =>
        new URL(request.url).searchParams.get("after") === "P-1"
          ? json(200, employeePage([benEmployee]))
          : json(200, employeePage([annaEmployee], "P-1")),
    });
    renderApp("/admin/employees", server);

    await user.click(await screen.findByRole("button", { name: "Load more" }));

    const ben = await screen.findByRole("link", { name: "Ben Huber" });
    await waitFor(() => expect(cardOf(ben)).toHaveFocus());
    expect(screen.queryByRole("button", { name: "Load more" })).not.toBeInTheDocument();
  });

  it("says so when the next page fails and keeps the focus on Load more", async () => {
    const user = userEvent.setup();
    renderApp(
      "/admin/employees",
      fakeServer({
        "GET /auth/session": () => json(200, adminSession),
        "GET /api/v1/teams": () => json(200, adminTeams),
        "GET /api/v1/employees": (request) =>
          new URL(request.url).searchParams.get("after") === "P-1"
            ? problem(403, "forbidden")
            : json(200, employeePage([annaEmployee], "P-1")),
      }),
    );

    const more = await screen.findByRole("button", { name: "Load more" });
    await user.click(more);

    expect(await screen.findByRole("alert")).toBeVisible();
    expect(screen.getByRole("button", { name: "Load more" })).toHaveFocus();
  });

  it("adds an employee, with the sign-in name in lower case, and shows the code once", async () => {
    const user = userEvent.setup();
    const bodies: Record<string, unknown>[] = [];
    let listed: TestEmployee[] = [annaEmployee];
    const server = employeesServer(undefined, {
      "GET /api/v1/employees": () => json(200, employeePage(listed)),
      "POST /api/v1/employees": async (request) => {
        bodies.push(await readBody(request));
        listed = [annaEmployee, { ...benEmployee, displayName: "Mia Brunner" }];
        return json(201, added, { "Cache-Control": "no-store" });
      },
    });
    const { services } = renderApp("/admin/employees", server);

    const dialog = await openAddDialog(user);
    expect(within(dialog).getByText("…@demo")).toBeVisible();
    await fillIn(user, dialog, {
      personnelNumber: " P-9 ",
      displayName: "Mia Brunner",
      localName: "Mia",
    });
    await user.selectOptions(within(dialog).getByRole("combobox", { name: "Team" }), "Kitchen");
    await user.click(within(dialog).getByRole("button", { name: "Add" }));

    const details = await screen.findByRole("dialog", { name: "Hand over these details" });
    expect(bodies).toEqual([
      { personnelNumber: "P-9", displayName: "Mia Brunner", localName: "mia", teamId: kitchen },
    ]);
    expect(details).toHaveTextContent("mia@demo");
    expect(details).toHaveTextContent("K7QF-2M9X-RT4P");
    expect(details).toHaveTextContent(
      "Mia Brunner activates the account with them and chooses a password. The code is shown only now and expires on Dec 10, 2026, 5:00 PM (Europe/Zurich).",
    );
    expect(
      JSON.stringify(
        services.queryClient
          .getQueryCache()
          .getAll()
          .map((query) => query.state.data),
      ),
    ).not.toContain("K7QF");

    await user.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: "Hand over these details" })).toBeVisible();
    await user.click(within(details).getByRole("button", { name: "Done" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(await screen.findByText("Mia Brunner was added.")).toBeVisible();
    expect(screen.getByRole("link", { name: "Mia Brunner" })).toBeVisible();
    expect(document.body).not.toHaveTextContent("K7QF-2M9X-RT4P");
  });

  it("sends no team when none is chosen", async () => {
    const user = userEvent.setup();
    const bodies: Record<string, unknown>[] = [];
    renderApp(
      "/admin/employees",
      employeesServer(undefined, {
        "POST /api/v1/employees": async (request) => {
          bodies.push(await readBody(request));
          return json(201, added);
        },
      }),
    );

    const dialog = await openAddDialog(user);
    await fillIn(user, dialog, {
      personnelNumber: "P-9",
      displayName: "Mia Brunner",
      localName: "mia",
    });
    await user.click(within(dialog).getByRole("button", { name: "Add" }));

    await screen.findByRole("dialog", { name: "Hand over these details" });
    expect(bodies[0]).toMatchObject({ teamId: null });
  });

  it("checks the fields before sending", async () => {
    const user = userEvent.setup();
    const server = employeesServer();
    renderApp("/admin/employees", server);

    const dialog = await openAddDialog(user);
    await fillIn(user, dialog, { personnelNumber: "P 9", displayName: "Mia", localName: "-mia" });
    await user.click(within(dialog).getByRole("button", { name: "Add" }));

    expect(
      await within(dialog).findByText(
        "Use 1 to 50 letters, digits or - _ . /, with at least one letter or digit.",
      ),
    ).toBeVisible();
    expect(
      within(dialog).getByText(
        "Use lower-case letters, digits and . _ -, starting with a letter or digit.",
      ),
    ).toBeVisible();
    expect(within(dialog).getByRole("textbox", { name: /Personnel number/ })).toHaveFocus();
    expect(server.requests.some((request) => request.method === "POST")).toBe(false);
  });

  it("puts a taken personnel number or sign-in name on its field", async () => {
    const user = userEvent.setup();
    const answers = [problem(409, "personnel-number-taken"), problem(409, "sign-in-name-taken")];
    renderApp(
      "/admin/employees",
      employeesServer(undefined, {
        "POST /api/v1/employees": () => answers.shift() ?? problem(500, "server-error"),
      }),
    );

    const dialog = await openAddDialog(user);
    await fillIn(user, dialog, {
      personnelNumber: "P-1",
      displayName: "Mia Brunner",
      localName: "anna",
    });
    await user.click(within(dialog).getByRole("button", { name: "Add" }));

    expect(
      await within(dialog).findByText("Another employee has this personnel number."),
    ).toBeVisible();
    expect(within(dialog).getByRole("textbox", { name: /Personnel number/ })).toHaveFocus();

    await user.click(within(dialog).getByRole("button", { name: "Add" }));

    expect(await within(dialog).findByText("This sign-in name is taken.")).toBeVisible();
    expect(within(dialog).getByRole("textbox", { name: /Sign-in name/ })).toHaveFocus();
  });

  it("gets a new code when the same details are saved again after no answer", async () => {
    const user = userEvent.setup();
    let calls = 0;
    const server = employeesServer(undefined, {
      "POST /api/v1/employees": () => {
        calls += 1;
        if (calls === 1) {
          throw new TypeError("Failed to fetch");
        }

        return json(201, added);
      },
    });
    renderApp("/admin/employees", server);
    const lists = () =>
      server.requests.filter(
        (request) => request.method === "GET" && request.url.includes("/api/v1/employees"),
      ).length;

    const dialog = await openAddDialog(user);
    const before = lists();
    await fillIn(user, dialog, {
      personnelNumber: "P-9",
      displayName: "Mia Brunner",
      localName: "mia",
    });
    await user.click(within(dialog).getByRole("button", { name: "Add" }));
    expect(await within(dialog).findByRole("alert")).toHaveTextContent(
      "The server cannot be reached. Check your connection and try again.",
    );
    await waitFor(() => expect(lists()).toBeGreaterThan(before));
    await user.click(within(dialog).getByRole("button", { name: "Add" }));

    const details = await screen.findByRole("dialog", { name: "Hand over these details" });
    expect(details).toHaveTextContent("K7QF-2M9X-RT4P");
  });

  it("explains a taken value only when an unanswered attempt used it", async () => {
    const user = userEvent.setup();
    const answers = [
      problem(502, "bad-gateway"),
      problem(409, "personnel-number-taken"),
      problem(409, "personnel-number-taken"),
    ];
    renderApp(
      "/admin/employees",
      employeesServer(undefined, {
        "POST /api/v1/employees": () => answers.shift() ?? problem(500, "server-error"),
      }),
    );

    const dialog = await openAddDialog(user);
    await fillIn(user, dialog, {
      personnelNumber: "P-9",
      displayName: "Mia Brunner",
      localName: "mia",
    });
    await user.click(within(dialog).getByRole("button", { name: "Add" }));
    await within(dialog).findByRole("alert");
    const signInName = within(dialog).getByRole("textbox", { name: /Sign-in name/ });
    await user.clear(signInName);
    await user.type(signInName, "mia.brunner");
    await user.click(within(dialog).getByRole("button", { name: "Add" }));

    expect(
      await within(dialog).findByText(
        "Your earlier attempt got no answer and may have added this person. Look for them in the list, or save again with the same personnel number, name and sign-in name as then to get a new activation code.",
      ),
    ).toBeVisible();

    const personnelNumber = within(dialog).getByRole("textbox", { name: /Personnel number/ });
    await user.clear(personnelNumber);
    await user.type(personnelNumber, "P-10");
    await user.click(within(dialog).getByRole("button", { name: "Add" }));

    expect(
      await within(dialog).findByText("Another employee has this personnel number."),
    ).toBeVisible();
  });

  it("marks a team removed meanwhile and reloads the teams", async () => {
    const user = userEvent.setup();
    const server = employeesServer(undefined, {
      "POST /api/v1/employees": () => problem(404, "not-found"),
    });
    renderApp("/admin/employees", server);

    const dialog = await openAddDialog(user);
    await fillIn(user, dialog, {
      personnelNumber: "P-9",
      displayName: "Mia Brunner",
      localName: "mia",
    });
    await user.selectOptions(within(dialog).getByRole("combobox", { name: "Team" }), "Service");
    await user.click(within(dialog).getByRole("button", { name: "Add" }));

    expect(await within(dialog).findByText("Choose a team that exists.")).toBeVisible();
    await waitFor(() =>
      expect(
        server.requests.filter((request) => request.url.endsWith("/api/v1/teams")),
      ).toHaveLength(2),
    );
  });

  it("closes the form on Escape without adding anyone", async () => {
    const user = userEvent.setup();
    const server = employeesServer();
    renderApp("/admin/employees", server);

    await openAddDialog(user);
    await user.keyboard("{Escape}");

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(server.requests.some((request) => request.method === "POST")).toBe(false);
  });
});
