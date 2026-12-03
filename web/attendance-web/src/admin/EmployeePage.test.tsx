import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { saveFile } from "../app/saveFile";
import { adminTeams, annaEmployee, formerEmployee, type TestEmployee } from "../test/admin";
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
import { kitchen, service } from "../test/team";

vi.mock("../app/saveFile", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  saveFile: vi.fn<(contents: Blob, name: string) => void>(),
}));

function employeeServer(employee: TestEmployee, writes: Record<string, Handler> = {}) {
  let current: TestEmployee = employee;
  const server = fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "GET /auth/session": () => json(200, adminSession),
    "GET /api/v1/teams": () => json(200, adminTeams),
    [`GET /api/v1/employees/${employee.id}`]: () =>
      json(200, current, { ETag: `"${current.version}"` }),
    ...writes,
  });
  return {
    server,
    change: (next: TestEmployee) => {
      current = next;
    },
  };
}

const annaPage = `/admin/employees/${annaEmployee.id}`;

const STALE =
  "Someone changed this employee since it was loaded. The page now shows the current details; check them and save again.";

async function confirm(
  user: ReturnType<typeof userEvent.setup>,
  button: string,
  title: string,
  action: string,
) {
  await user.click(await screen.findByRole("button", { name: button }));
  const dialog = await screen.findByRole("dialog", { name: title });
  await user.click(within(dialog).getByRole("button", { name: action }));
  return dialog;
}

describe("an employee's page", () => {
  beforeEach(() => {
    vi.mocked(saveFile).mockClear();
  });

  it("shows the details and leads back to the list it came from", async () => {
    renderApp(annaPage, employeeServer(annaEmployee).server);

    expect(await screen.findByRole("heading", { name: "Anna Keller", level: 1 })).toBeVisible();
    const details = screen.getByRole("heading", { name: "Details" }).closest("div");
    expect(details).toHaveTextContent("Personnel numberP-1");
    expect(details).toHaveTextContent("Sign-in nameanna@demo");
    expect(details).toHaveTextContent("AccountCan sign in");
    expect(screen.getByRole("link", { name: "Back to the employees" })).toHaveAttribute(
      "href",
      "/admin/employees",
    );
    expect(screen.getByRole("combobox", { name: "Team" })).toHaveDisplayValue("Kitchen");
  });

  it("warns when the account and the employee record disagree", async () => {
    renderApp(`/admin/employees/${formerEmployee.id}`, employeeServer(formerEmployee).server);

    expect(
      await screen.findByText(
        "The account and the employee record disagree: the record is inactive, but the account can sign in. Deactivate or reactivate the employee to bring them in line.",
      ),
    ).toBeVisible();
    expect(screen.getByRole("button", { name: "Reset password" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Reset second step" })).toBeDisabled();
    expect(
      screen.getByText("Reactivate the employee before resetting their password or second step."),
    ).toBeVisible();
    expect(screen.getByRole("button", { name: "Deactivate" })).toBeVisible();
    expect(screen.getByRole("button", { name: "Reactivate" })).toBeVisible();
  });

  it("offers no resets while a reactivation is only half done", async () => {
    const halfActive: TestEmployee = { ...annaEmployee, accountActive: false };
    renderApp(annaPage, employeeServer(halfActive).server);

    expect(
      await screen.findByText(
        "The account and the employee record disagree: the record is active, but the account cannot sign in. Deactivate or reactivate the employee to bring them in line.",
      ),
    ).toBeVisible();
    expect(screen.getByRole("button", { name: "Reset password" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Reset second step" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Deactivate" })).toBeVisible();
    expect(screen.getByRole("button", { name: "Reactivate" })).toBeVisible();
  });

  it("saves the name and team with the version it read", async () => {
    const user = userEvent.setup();
    const sent: { body: Record<string, unknown>; ifMatch: string | null }[] = [];
    const { server } = employeeServer(annaEmployee, {
      [`PUT /api/v1/employees/${annaEmployee.id}`]: async (request) => {
        sent.push({ body: await readBody(request), ifMatch: request.headers.get("If-Match") });
        return json(200, {
          ...annaEmployee,
          displayName: "Anna Meier",
          teamId: service,
          version: "GGGG.HHHH",
        });
      },
    });
    renderApp(annaPage, server);

    const name = await screen.findByRole("textbox", { name: /^Name/ });
    await user.clear(name);
    await user.type(name, "Anna Meier");
    await user.selectOptions(screen.getByRole("combobox", { name: "Team" }), "Service");
    await user.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByText("Saved.")).toBeVisible();
    expect(sent).toEqual([
      { body: { displayName: "Anna Meier", teamId: service }, ifMatch: '"AAAA.BBBB"' },
    ]);
    expect(screen.getByRole("heading", { name: "Anna Meier", level: 1 })).toBeVisible();
  });

  it("sends nothing when nothing changed", async () => {
    const user = userEvent.setup();
    const { server } = employeeServer(annaEmployee);
    renderApp(annaPage, server);

    await user.click(await screen.findByRole("button", { name: "Save" }));

    expect(await screen.findByText("Nothing was changed.")).toBeVisible();
    expect(server.requests.some((request) => request.method === "PUT")).toBe(false);
  });

  it("saves again with the new version when only a sign-in changed it", async () => {
    const user = userEvent.setup();
    const versions: (string | null)[] = [];
    const { server, change } = employeeServer(annaEmployee, {
      [`PUT /api/v1/employees/${annaEmployee.id}`]: (request) => {
        versions.push(request.headers.get("If-Match"));
        if (versions.length === 1) {
          change({ ...annaEmployee, version: "AAAA.ZZZZ" });
          return problem(412, "stale-version");
        }

        return json(200, { ...annaEmployee, displayName: "Anna Meier", version: "IIII.ZZZZ" });
      },
    });
    renderApp(annaPage, server);

    const name = await screen.findByRole("textbox", { name: /^Name/ });
    await user.clear(name);
    await user.type(name, "Anna Meier");
    await user.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByText("Saved.")).toBeVisible();
    expect(versions).toEqual(['"AAAA.BBBB"', '"AAAA.ZZZZ"']);
  });

  it("moves the focus to each message, also when the same one comes twice", async () => {
    const user = userEvent.setup();
    let saves = 0;
    const { server } = employeeServer(annaEmployee, {
      [`PUT /api/v1/employees/${annaEmployee.id}`]: async (request) => {
        saves += 1;
        const { displayName } = await readBody(request);
        return json(200, { ...annaEmployee, displayName, version: `AAAA.SAV${saves}` });
      },
    });
    renderApp(annaPage, server);

    const rename = async (next: string) => {
      const name = await screen.findByRole("textbox", { name: /^Name/ });
      await user.clear(name);
      await user.type(name, next);
      await user.click(screen.getByRole("button", { name: "Save" }));

      expect(await screen.findByRole("heading", { name: next, level: 1 })).toBeVisible();
      await waitFor(() => expect(screen.getByText("Saved.").closest("output")).toHaveFocus());
    };

    await rename("Anna Meier");
    await rename("Anna Meyer");
  });

  it("keeps the typed values and asks to save again when only versions changed twice", async () => {
    const user = userEvent.setup();
    const versions: (string | null)[] = [];
    const { server, change } = employeeServer(annaEmployee, {
      [`PUT /api/v1/employees/${annaEmployee.id}`]: (request) => {
        versions.push(request.headers.get("If-Match"));
        if (versions.length <= 2) {
          change({ ...annaEmployee, version: `AAAA.VER${versions.length}` });
          return problem(412, "stale-version");
        }

        return json(200, { ...annaEmployee, displayName: "Anna Meier", version: "AAAA.DONE" });
      },
    });
    renderApp(annaPage, server);

    const name = await screen.findByRole("textbox", { name: /^Name/ });
    await user.clear(name);
    await user.type(name, "Anna Meier");
    await user.click(screen.getByRole("button", { name: "Save" }));

    const warning = await screen.findByText(
      "This employee changed while you were saving, so nothing was saved. Your changes are still in the form; save again.",
    );
    await waitFor(() => expect(warning.closest("output")).toHaveFocus());
    expect(screen.getByRole("textbox", { name: /^Name/ })).toHaveValue("Anna Meier");
    await user.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByText("Saved.")).toBeVisible();
    expect(versions).toEqual(['"AAAA.BBBB"', '"AAAA.VER1"', '"AAAA.VER2"']);
  });

  it("shows the warning after a second stale answer and focuses it", async () => {
    const user = userEvent.setup();
    let puts = 0;
    const { server, change } = employeeServer(annaEmployee, {
      [`PUT /api/v1/employees/${annaEmployee.id}`]: () => {
        puts += 1;
        change(
          puts === 1
            ? { ...annaEmployee, version: "AAAA.ZZZZ" }
            : { ...annaEmployee, displayName: "Anna Keller-Huber", version: "AAAA.YYYY" },
        );
        return problem(412, "stale-version");
      },
    });
    renderApp(annaPage, server);

    const name = await screen.findByRole("textbox", { name: /^Name/ });
    await user.clear(name);
    await user.type(name, "Anna Meier");
    await user.click(screen.getByRole("button", { name: "Save" }));

    const warning = await screen.findByText(STALE);
    await waitFor(() => expect(warning.closest("output")).toHaveFocus());
    expect(screen.getByRole("textbox", { name: /^Name/ })).toHaveValue("Anna Keller-Huber");
    expect(puts).toBe(2);
  });

  it("shows what someone else changed meanwhile and asks to check it", async () => {
    const user = userEvent.setup();
    const { server, change } = employeeServer(annaEmployee, {
      [`PUT /api/v1/employees/${annaEmployee.id}`]: () => {
        change({ ...annaEmployee, displayName: "Anna Keller-Huber", version: "AAAA.YYYY" });
        return problem(412, "stale-version");
      },
    });
    renderApp(annaPage, server);

    await user.selectOptions(await screen.findByRole("combobox", { name: "Team" }), "Service");
    await user.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByText(STALE)).toBeVisible();
    expect(screen.getByRole("textbox", { name: /^Name/ })).toHaveValue("Anna Keller-Huber");
    expect(screen.getByRole("combobox", { name: "Team" })).toHaveDisplayValue("Kitchen");
    expect(server.requests.filter((request) => request.method === "PUT")).toHaveLength(1);
  });

  it("deactivates after a confirmation", async () => {
    const user = userEvent.setup();
    const { server } = employeeServer(annaEmployee, {
      [`POST /api/v1/employees/${annaEmployee.id}/deactivate`]: () =>
        json(200, {
          ...annaEmployee,
          status: "Inactive",
          accountActive: false,
          version: "JJJJ.KKKK",
        }),
    });
    renderApp(annaPage, server);

    await confirm(user, "Deactivate", "Deactivate Anna Keller?", "Deactivate");

    expect(await screen.findByText("Anna Keller is deactivated.")).toBeVisible();
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(screen.getByRole("button", { name: "Reactivate" })).toBeVisible();
    expect(screen.getByRole("button", { name: "Reset password" })).toBeDisabled();
  });

  it("sends the change the admin confirmed, even if the page reloaded meanwhile", async () => {
    const user = userEvent.setup();
    const posted: string[] = [];
    const inactive: TestEmployee = {
      ...annaEmployee,
      status: "Inactive",
      accountActive: false,
      version: "JJJJ.KKKK",
    };
    const { server, change } = employeeServer(annaEmployee, {
      [`POST /api/v1/employees/${annaEmployee.id}/deactivate`]: () => {
        posted.push("deactivate");
        return json(200, inactive);
      },
      [`POST /api/v1/employees/${annaEmployee.id}/reactivate`]: () => {
        posted.push("reactivate");
        return json(200, annaEmployee);
      },
    });
    const { services } = renderApp(annaPage, server);

    await user.click(await screen.findByRole("button", { name: "Deactivate" }));
    const dialog = await screen.findByRole("dialog", { name: "Deactivate Anna Keller?" });
    change(inactive);
    await act(() =>
      services.queryClient.refetchQueries({
        queryKey: ["admin", "employees", "one", annaEmployee.id],
      }),
    );
    await user.click(within(dialog).getByRole("button", { name: "Deactivate" }));

    await waitFor(() => expect(posted).toEqual(["deactivate"]));
  });

  it("reactivates after a confirmation", async () => {
    const user = userEvent.setup();
    const { server } = employeeServer(formerEmployee, {
      [`POST /api/v1/employees/${formerEmployee.id}/reactivate`]: () =>
        json(200, { ...formerEmployee, status: "Active", version: "LLLL.MMMM" }),
    });
    renderApp(`/admin/employees/${formerEmployee.id}`, server);

    await confirm(user, "Reactivate", "Reactivate Old Hand?", "Reactivate");

    expect(await screen.findByText("Old Hand is active again.")).toBeVisible();
    expect(screen.queryByText(/disagree/)).not.toBeInTheDocument();
  });

  it("resets the password after the admin confirms it is them, and shows the new code once", async () => {
    const user = userEvent.setup();
    let fresh = false;
    const { server, change } = employeeServer(annaEmployee, {
      [`POST /api/v1/employees/${annaEmployee.id}/activation-code`]: () => {
        if (!fresh) {
          return problem(403, "reauthentication-required");
        }

        change({ ...annaEmployee, version: "AAAA.NNNN" });
        return json(200, {
          employeeId: annaEmployee.id,
          signInName: "anna@demo",
          activationCode: "R3SE-T7CO-DE42",
          activationCodeExpiresAt: "2026-12-10T16:00:00Z",
        });
      },
      "POST /auth/sign-in": () => {
        fresh = true;
        return json(200, { next: "signed-in" });
      },
    });
    renderApp(annaPage, server);

    await confirm(user, "Reset password", "Reset the password of Anna Keller?", "Reset");
    const reauthentication = await screen.findByRole("dialog", { name: "Confirm it's you" });
    await user.type(within(reauthentication).getByLabelText(/^password/i), "Admin-Tour-2026");
    await user.click(within(reauthentication).getByRole("button", { name: "Sign in" }));

    const details = await screen.findByRole("dialog", { name: "Hand over the new details" });
    expect(details).toHaveTextContent("R3SE-T7CO-DE42");
    expect(details).toHaveTextContent("Anna Keller chooses a new password with them.");
    await user.click(within(details).getByRole("button", { name: "Done" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(document.body).not.toHaveTextContent("R3SE-T7CO-DE42");
    const employeePath = `/api/v1/employees/${annaEmployee.id}`;
    const reset = server.requests.findLastIndex((request) =>
      request.url.endsWith(`${employeePath}/activation-code`),
    );
    await waitFor(() =>
      expect(
        server.requests.findLastIndex(
          (request) => request.method === "GET" && request.url.endsWith(employeePath),
        ),
      ).toBeGreaterThan(reset),
    );
  });

  it("says when the employee was deactivated before a reset", async () => {
    const user = userEvent.setup();
    const { server, change } = employeeServer(annaEmployee, {
      [`POST /api/v1/employees/${annaEmployee.id}/second-factor/reset`]: () => {
        change({ ...annaEmployee, status: "Inactive", accountActive: false, version: "OOOO.PPPP" });
        return problem(409, "employee-inactive");
      },
    });
    renderApp(annaPage, server);

    await confirm(user, "Reset second step", "Reset the second step of Anna Keller?", "Reset");

    expect(
      await screen.findByText("This employee is inactive. Reactivate them first."),
    ).toBeVisible();
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Reset second step" })).toBeDisabled();
  });

  it("resets the second step", async () => {
    const user = userEvent.setup();
    const { server } = employeeServer(annaEmployee, {
      [`POST /api/v1/employees/${annaEmployee.id}/second-factor/reset`]: () =>
        json(200, { ...annaEmployee, version: "AAAA.QQQQ" }),
    });
    renderApp(annaPage, server);

    await confirm(user, "Reset second step", "Reset the second step of Anna Keller?", "Reset");

    expect(await screen.findByText("The second step of Anna Keller is reset.")).toBeVisible();
  });

  it("downloads the data export under the server's file name", async () => {
    const user = userEvent.setup();
    const { server } = employeeServer(annaEmployee, {
      [`GET /api/v1/employees/${annaEmployee.id}/data-export`]: () =>
        new Response('{"employee":{}}', {
          status: 200,
          headers: {
            "Content-Type": "application/json",
            "Content-Disposition": 'attachment; filename="employee-P-1-2026-12-03.json"',
          },
        }),
    });
    renderApp(annaPage, server);

    await user.click(await screen.findByRole("button", { name: "Download" }));

    await waitFor(() => expect(saveFile).toHaveBeenCalledTimes(1));
    const [contents, name] = vi.mocked(saveFile).mock.calls[0] ?? [];
    expect(name).toBe("employee-P-1-2026-12-03.json");
    expect(await contents?.text()).toBe('{"employee":{}}');
  });

  it("says when the export fails", async () => {
    const user = userEvent.setup();
    const { server } = employeeServer(annaEmployee, {
      [`GET /api/v1/employees/${annaEmployee.id}/data-export`]: () =>
        problem(503, "service-unavailable"),
    });
    renderApp(annaPage, server);

    await user.click(await screen.findByRole("button", { name: "Download" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The service is unavailable right now. Please try again in a moment.",
    );
    expect(saveFile).not.toHaveBeenCalled();
  });

  it("keeps an unknown current team selectable", async () => {
    renderApp(
      annaPage,
      employeeServer({ ...annaEmployee, teamId: kitchen.replace("a1", "a9") }).server,
    );

    expect(await screen.findByRole("combobox", { name: "Team" })).toHaveDisplayValue(
      "Current team",
    );
  });
});
