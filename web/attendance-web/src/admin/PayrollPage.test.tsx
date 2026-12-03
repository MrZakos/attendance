import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { saveFile } from "../app/saveFile";
import {
  adminSession,
  antiforgeryTokens,
  fakeServer,
  json,
  readBody,
  type Handler,
} from "../test/fakeServer";
import { renderApp } from "../test/renderApp";

vi.mock("../app/saveFile", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  saveFile: vi.fn<(contents: Blob, name: string) => void>(),
}));

const november = "/admin/payroll?date=2026-11-01";

function payrollServer(writes: Record<string, Handler> = {}) {
  return fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "GET /auth/session": () => json(200, adminSession),
    "GET /api/v1/months": (request) => {
      const year = new URL(request.url).searchParams.get("year") ?? "";
      return json(
        200,
        Array.from({ length: 12 }, (_, index) => ({
          month: `${year}-${String(index + 1).padStart(2, "0")}`,
          status: "Open",
        })),
      );
    },
    "POST /api/v1/months/2026-11/lock": () => json(200, { month: "2026-11", status: "Locked" }),
    "POST /api/v1/months/2026-11/reopen": () => json(200, { month: "2026-11", status: "Open" }),
    "GET /api/v1/months/2026-11/export": (request) => {
      const format = new URL(request.url).searchParams.get("format") ?? "";
      return new Response(new Blob(["kind,personnelNumber\r\n"]), {
        status: 200,
        headers: {
          "Content-Type": format === "csv" ? "text/csv" : "application/octet-stream",
          "Content-Disposition": `attachment; filename=payroll-sample-2026-11.${format}`,
        },
      });
    },
    ...writes,
  });
}

function calls(server: ReturnType<typeof payrollServer>, method: string, path: string) {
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

describe("the payroll page", () => {
  beforeEach(() => {
    vi.mocked(saveFile).mockClear();
  });

  it("always says that it shows samples", async () => {
    renderApp(november, payrollServer());

    expect(await screen.findByText("Sample data")).toBeVisible();
    expect(
      screen.getByText(
        "Payroll is a demonstration: nothing is stored, no month is ever locked, and the files hold made-up people.",
      ),
    ).toBeVisible();
    expect(screen.getByRole("heading", { name: "November 2026", level: 2 })).toBeVisible();
    expect(await screen.findByText("Open")).toBeVisible();
    expect(screen.queryByRole("group", { name: "View" })).toBeNull();
  });

  it("starts at last month", async () => {
    vi.useFakeTimers({ toFake: ["Date"], now: new Date("2027-01-15T10:00:00Z") });
    try {
      const server = payrollServer();
      renderApp("/admin/payroll", server);

      expect(await screen.findByRole("heading", { name: "December 2026", level: 2 })).toBeVisible();
      await waitFor(() =>
        expect(
          calls(server, "GET", "/api/v1/months").map((request) =>
            new URL(request.url).searchParams.get("year"),
          )[0],
        ).toBe("2026"),
      );
    } finally {
      vi.useRealTimers();
    }
  });

  it("locks after a confirmation and says what the sample answered", async () => {
    const user = userEvent.setup();
    const server = payrollServer();
    renderApp(november, server);

    await user.click(await screen.findByRole("button", { name: "Lock month" }));
    const dialog = await screen.findByRole("dialog", { name: "Lock November 2026?" });
    await user.click(within(dialog).getByRole("button", { name: "Lock month" }));

    await expectFocusedNotice(
      "The sample answered that November 2026 is locked. Nothing is stored, so the month still shows as open.",
    );
    expect(calls(server, "POST", "/api/v1/months/2026-11/lock")).toHaveLength(1);
    await waitFor(() => expect(calls(server, "GET", "/api/v1/months").length).toBeGreaterThan(1));
  });

  it("reopens with a reason", async () => {
    const user = userEvent.setup();
    const server = payrollServer();
    renderApp(november, server);

    await user.click(await screen.findByRole("button", { name: "Reopen month" }));
    const dialog = await screen.findByRole("dialog", { name: "Reopen November 2026" });
    await user.click(within(dialog).getByRole("button", { name: "Reopen month" }));
    const reason = within(dialog).getByRole("textbox", { name: "Reason" });
    await waitFor(() => expect(reason).toHaveFocus());
    expect(reason).toHaveAccessibleDescription(
      "Enter a reason of at most 500 characters on one line.",
    );
    expect(calls(server, "POST", "/api/v1/months/2026-11/reopen")).toHaveLength(0);

    await user.type(reason, "Late correction for Anna");
    await user.click(within(dialog).getByRole("button", { name: "Reopen month" }));

    await expectFocusedNotice("The sample answered that November 2026 is open. Nothing is stored.");
    const [reopen] = calls(server, "POST", "/api/v1/months/2026-11/reopen");
    expect(await bodyOf(reopen)).toEqual({ reason: "Late correction for Anna" });
  });

  it("puts a refused reason on its field", async () => {
    const user = userEvent.setup();
    renderApp(
      november,
      payrollServer({
        "POST /api/v1/months/2026-11/reopen": () =>
          json(
            400,
            { status: 400, code: "invalid-request", errors: { reason: ["Give a reason."] } },
            { "Content-Type": "application/problem+json" },
          ),
      }),
    );

    await user.click(await screen.findByRole("button", { name: "Reopen month" }));
    const dialog = await screen.findByRole("dialog", { name: "Reopen November 2026" });
    const reason = within(dialog).getByRole("textbox", { name: "Reason" });
    await user.type(reason, "x");
    await user.click(within(dialog).getByRole("button", { name: "Reopen month" }));

    await waitFor(() => expect(reason).toHaveFocus());
    expect(reason).toHaveAccessibleDescription(
      "Enter a reason of at most 500 characters on one line.",
    );
  });

  it("downloads the sample files under the server's names", async () => {
    const user = userEvent.setup();
    const server = payrollServer();
    renderApp(november, server);

    await user.click(await screen.findByRole("button", { name: "Download CSV" }));
    await waitFor(() => expect(saveFile).toHaveBeenCalledTimes(1));
    await user.click(screen.getByRole("button", { name: "Download Excel" }));
    await waitFor(() => expect(saveFile).toHaveBeenCalledTimes(2));

    expect(vi.mocked(saveFile).mock.calls.map(([, name]) => name)).toEqual([
      "payroll-sample-2026-11.csv",
      "payroll-sample-2026-11.xlsx",
    ]);
    expect(
      calls(server, "GET", "/api/v1/months/2026-11/export").map((request) =>
        new URL(request.url).searchParams.get("format"),
      ),
    ).toEqual(["csv", "xlsx"]);
  });

  it("moves between months and asks for another year when needed", async () => {
    const user = userEvent.setup();
    const server = payrollServer();
    const { router } = renderApp("/admin/payroll?date=2026-01-01", server);

    await user.click(await screen.findByRole("button", { name: "Earlier" }));

    expect(await screen.findByRole("heading", { name: "December 2025", level: 2 })).toBeVisible();
    expect(router.state.location.search).toBe("?date=2025-12-01");
    await waitFor(() =>
      expect(
        calls(server, "GET", "/api/v1/months").map((request) =>
          new URL(request.url).searchParams.get("year"),
        ),
      ).toEqual(["2026", "2025"]),
    );
  });
});
