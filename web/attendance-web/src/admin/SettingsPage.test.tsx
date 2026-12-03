import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import {
  adminSession,
  antiforgeryTokens,
  fakeServer,
  json,
  readBody,
  type Handler,
} from "../test/fakeServer";
import { renderApp } from "../test/renderApp";

const stored = { missingClockOutLimitHours: 14, retentionYears: 5, requireEmployeeMfa: false };

function settingsServer(patch: Handler, current: () => typeof stored = () => stored) {
  let reads = 0;
  return fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "GET /auth/session": () => json(200, adminSession),
    "GET /api/v1/company/settings": () => {
      reads += 1;
      return json(200, current(), { ETag: `"v${reads}"` });
    },
    "PATCH /api/v1/company/settings": patch,
  });
}

function patches(server: ReturnType<typeof settingsServer>) {
  return server.requests.filter((request) => request.method === "PATCH");
}

async function bodyOf(request: Request | undefined) {
  expect(request).toBeDefined();
  return request === undefined ? {} : readBody(request);
}

async function expectFocusedNotice(text: string) {
  const notice = await screen.findByText(text);
  await waitFor(() => expect(notice.closest("output")).toHaveFocus());
}

describe("the settings page", () => {
  it("states that nothing is deleted and saves only what changed", async () => {
    const user = userEvent.setup();
    const server = settingsServer(async (request) =>
      json(200, { ...stored, ...(await readBody(request)) }, { ETag: '"v9"' }),
    );
    renderApp("/admin/settings", server);

    const limit = await screen.findByRole("spinbutton", {
      name: "Missing clock-out after (hours)",
    });
    expect(limit).toHaveValue(14);
    expect(
      screen.getByRole("spinbutton", { name: "Retention (years)" }),
    ).toHaveAccessibleDescription(
      "Stored for the record only: attendance records are kept, and nothing is ever deleted automatically. From 5 to 30 years.",
    );
    await user.clear(limit);
    await user.type(limit, "10.5");
    await user.click(screen.getByRole("switch", { name: "Employees must use a second step" }));
    await user.click(screen.getByRole("button", { name: "Save" }));

    await expectFocusedNotice("Saved.");
    const [patch] = patches(server);
    expect(patch?.headers.get("If-Match")).toBe('"v1"');
    expect(await bodyOf(patch)).toEqual({
      missingClockOutLimitHours: 10.5,
      requireEmployeeMfa: true,
    });
    expect(screen.getByRole("spinbutton", { name: "Missing clock-out after (hours)" })).toHaveValue(
      10.5,
    );
    expect(screen.getByRole("switch", { name: "Employees must use a second step" })).toBeChecked();

    await user.click(screen.getByRole("button", { name: /^Language EN/ }));
    await user.click(within(screen.getByRole("menu")).getByRole("menuitem", { name: "Deutsch" }));
    expect(await screen.findByText("Gespeichert.")).toBeVisible();
  });

  it("sends nothing when nothing changed", async () => {
    const user = userEvent.setup();
    const server = settingsServer(() => json(500, {}));
    renderApp("/admin/settings", server);

    await user.click(await screen.findByRole("button", { name: "Save" }));

    await expectFocusedNotice("Nothing was changed.");
    expect(patches(server)).toHaveLength(0);
  });

  it("checks the ranges before sending", async () => {
    const user = userEvent.setup();
    const server = settingsServer(() => json(500, {}));
    renderApp("/admin/settings", server);

    const limit = await screen.findByRole("spinbutton", {
      name: "Missing clock-out after (hours)",
    });
    await user.clear(limit);
    await user.type(limit, "0.5");
    const retention = screen.getByRole("spinbutton", { name: "Retention (years)" });
    await user.clear(retention);
    await user.click(screen.getByRole("button", { name: "Save" }));

    await waitFor(() => expect(limit).toHaveFocus());
    expect(limit).toHaveAccessibleDescription("Enter a number of hours from 1 to 24.");
    expect(retention).toHaveAccessibleDescription("Enter whole years from 5 to 30.");
    expect(patches(server)).toHaveLength(0);
  });

  it("puts a refused value on its field", async () => {
    const user = userEvent.setup();
    renderApp(
      "/admin/settings",
      settingsServer(() =>
        json(
          400,
          {
            status: 400,
            code: "invalid-request",
            errors: { retentionYears: ["This value is out of range."] },
          },
          { "Content-Type": "application/problem+json" },
        ),
      ),
    );

    const retention = await screen.findByRole("spinbutton", { name: "Retention (years)" });
    await user.clear(retention);
    await user.type(retention, "6");
    await user.click(screen.getByRole("button", { name: "Save" }));

    await waitFor(() => expect(retention).toHaveFocus());
    expect(retention).toHaveAccessibleDescription("Enter whole years from 5 to 30.");
  });

  it("shows the current values after someone else changed them", async () => {
    const user = userEvent.setup();
    let current = stored;
    const server = settingsServer(
      () => {
        current = { ...stored, retentionYears: 10 };
        return json(
          412,
          { status: 412, code: "stale-version" },
          { "Content-Type": "application/problem+json" },
        );
      },
      () => current,
    );
    renderApp("/admin/settings", server);

    const retention = await screen.findByRole("spinbutton", { name: "Retention (years)" });
    await user.clear(retention);
    await user.type(retention, "7");
    await user.click(screen.getByRole("button", { name: "Save" }));

    await expectFocusedNotice(
      "The settings changed since the page was loaded. The page now shows the current values; make your change again.",
    );
    await waitFor(() =>
      expect(screen.getByRole("spinbutton", { name: "Retention (years)" })).toHaveValue(10),
    );
  });
});
