import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import {
  antiforgeryTokens,
  employeeSession,
  fakeServer,
  json,
  noContent,
  operatorSession,
  problem,
  readBody,
} from "../test/fakeServer";
import { renderApp } from "../test/renderApp";
import { setWideScreen } from "../test/screenWidth";

type Listed = { id: string; code: string; name: string; status: string; timeZoneId: string };

function platformServer() {
  const companies: Listed[] = [
    { id: "c1", code: "demo", name: "Demo AG", status: "Active", timeZoneId: "Europe/Zurich" },
    {
      id: "c2",
      code: "pause",
      name: "Pause GmbH",
      status: "Suspended",
      timeZoneId: "Europe/Berlin",
    },
  ];
  return fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "GET /auth/session": () => json(200, operatorSession),
    "GET /api/v1/platform/tenants": () => json(200, companies),
    "POST /api/v1/platform/tenants": async (request) => {
      const body = await readBody(request);
      if (companies.some((company) => company.code === body.code)) {
        return problem(409, "company-code-taken");
      }

      companies.push({
        id: "c3",
        status: "Active",
        code: String(body.code),
        name: String(body.name),
        timeZoneId: String(body.timeZoneId),
      });
      return json(201, { id: "c3" });
    },
    "POST /api/v1/platform/tenants/c1/admins": () =>
      json(200, {
        userId: "u1",
        signInName: "chef@demo",
        activationCode: "WXYZ-1234-ABCD",
        expiresAt: "2026-07-08T06:30:00Z",
      }),
    "POST /api/v1/platform/tenants/c1/suspend": () => {
      const demo = companies.find((company) => company.id === "c1");
      if (demo !== undefined) {
        demo.status = "Suspended";
      }

      return noContent();
    },
  });
}

describe("the operator's companies", () => {
  it("are where the operator lands", async () => {
    const { router } = renderApp("/", platformServer());

    await waitFor(() => expect(router.state.location.pathname).toBe("/platform/companies"));
  });

  it("are listed as cards with their code, zone and status on a phone", async () => {
    renderApp("/platform/companies", platformServer());

    const list = await screen.findByRole("list", { name: "Companies" });
    const cards = within(list).getAllByRole("listitem");
    expect(cards).toHaveLength(2);
    expect(cards[0]).toContainElement(screen.getByRole("heading", { name: "Demo AG" }));
    expect(cards[0]).toHaveTextContent("Code: demo");
    expect(cards[0]).toHaveTextContent("Time zone: Europe/Zurich");
    expect(cards[0]).toHaveTextContent("Active");
    expect(cards[1]).toHaveTextContent("Suspended");
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
  });

  it("are listed in a table on a wider screen", async () => {
    setWideScreen(true);
    renderApp("/platform/companies", platformServer());

    const table = await screen.findByRole("table", { name: "Companies" });
    const rows = within(table).getAllByRole("row");
    expect(rows[1]).toHaveTextContent("Demo AG");
    expect(rows[1]).toHaveTextContent("Europe/Zurich");
    expect(rows[1]).toHaveTextContent("Active");
    expect(rows[1]).toContainElement(screen.getByRole("button", { name: "Suspend: Demo AG" }));
    expect(rows[2]).toHaveTextContent("Suspended");
    expect(rows[2]).toContainElement(screen.getByRole("button", { name: "Resume: Pause GmbH" }));
  });

  it("gain a new company in Zurich time by default", async () => {
    const user = userEvent.setup();
    const server = platformServer();
    renderApp("/platform/companies", server);

    await user.click(await screen.findByRole("button", { name: "New company" }));
    const dialog = await screen.findByRole("dialog", { name: "New company" });
    await user.type(within(dialog).getByLabelText(/^name/i), "Muster AG");
    await user.type(within(dialog).getByLabelText(/^code/i), "muster");
    await user.click(within(dialog).getByRole("button", { name: "Create" }));

    expect(await screen.findByText("Muster AG")).toBeInTheDocument();
    const created = server.requests.find(
      (request) => request.method === "POST" && request.url.endsWith("/platform/tenants"),
    );
    expect(await created?.json()).toEqual({
      name: "Muster AG",
      code: "muster",
      timeZoneId: "Europe/Zurich",
    });
  });

  it("gain a new company in the zone the operator chooses", async () => {
    const user = userEvent.setup();
    const server = platformServer();
    renderApp("/platform/companies", server);

    await user.click(await screen.findByRole("button", { name: "New company" }));
    const dialog = await screen.findByRole("dialog", { name: "New company" });
    await user.type(within(dialog).getByLabelText(/^name/i), "Berlin GmbH");
    await user.type(within(dialog).getByLabelText(/^code/i), "berlin");
    const zone = within(dialog).getByRole("combobox", { name: /time zone/i });
    await user.clear(zone);
    await user.type(zone, "Europe/Berl");
    await user.click(await screen.findByRole("option", { name: "Europe/Berlin" }));
    await user.click(within(dialog).getByRole("button", { name: "Create" }));

    expect(await screen.findByText("Berlin GmbH")).toBeInTheDocument();
    const created = server.requests.find(
      (request) => request.method === "POST" && request.url.endsWith("/platform/tenants"),
    );
    expect(await created?.json()).toEqual({
      name: "Berlin GmbH",
      code: "berlin",
      timeZoneId: "Europe/Berlin",
    });
  });

  it("put the focus on a field the server refused", async () => {
    const user = userEvent.setup();
    renderApp(
      "/platform/companies",
      fakeServer({
        "GET /auth/antiforgery": antiforgeryTokens(),
        "GET /auth/session": () => json(200, operatorSession),
        "GET /api/v1/platform/tenants": () => json(200, []),
        "POST /api/v1/platform/tenants": () =>
          json(400, { status: 400, code: "invalid-request", errors: { name: ["Name"] } }),
      }),
    );

    await user.click(await screen.findByRole("button", { name: "New company" }));
    const dialog = await screen.findByRole("dialog", { name: "New company" });
    await user.type(within(dialog).getByLabelText(/^name/i), "Muster AG");
    await user.type(within(dialog).getByLabelText(/^code/i), "muster");
    await user.click(within(dialog).getByRole("button", { name: "Create" }));

    const name = within(dialog).getByLabelText(/^name/i);
    await waitFor(() => expect(name).toHaveFocus());
    expect(name).toHaveAccessibleDescription("This value is not valid.");
  });

  it("put the focus on a time zone the server refused, and say why", async () => {
    const user = userEvent.setup();
    renderApp(
      "/platform/companies",
      fakeServer({
        "GET /auth/antiforgery": antiforgeryTokens(),
        "GET /auth/session": () => json(200, operatorSession),
        "GET /api/v1/platform/tenants": () => json(200, []),
        "POST /api/v1/platform/tenants": () =>
          json(400, { status: 400, code: "invalid-request", errors: { timeZoneId: ["Zone"] } }),
      }),
    );

    await user.click(await screen.findByRole("button", { name: "New company" }));
    const dialog = await screen.findByRole("dialog", { name: "New company" });
    await user.type(within(dialog).getByLabelText(/^name/i), "Muster AG");
    await user.type(within(dialog).getByLabelText(/^code/i), "muster");
    await user.click(within(dialog).getByRole("button", { name: "Create" }));

    const zone = within(dialog).getByRole("combobox", { name: /time zone/i });
    await waitFor(() => expect(zone).toHaveFocus());
    expect(zone).toHaveAccessibleDescription("This value is not valid.");
  });

  it("refuse a code another company uses", async () => {
    const user = userEvent.setup();
    renderApp("/platform/companies", platformServer());

    await user.click(await screen.findByRole("button", { name: "New company" }));
    const dialog = await screen.findByRole("dialog", { name: "New company" });
    await user.type(within(dialog).getByLabelText(/^name/i), "Second Demo");
    await user.type(within(dialog).getByLabelText(/^code/i), "demo");
    await user.click(within(dialog).getByRole("button", { name: "Create" }));

    expect(await within(dialog).findByRole("alert")).toHaveTextContent(
      "Another company already uses this code.",
    );
  });

  it("show an admin's activation code once, ready to hand over", async () => {
    const user = userEvent.setup();
    renderApp("/platform/companies", platformServer());

    await user.click(await screen.findByRole("button", { name: "Invite admin: Demo AG" }));
    const dialog = await screen.findByRole("dialog", { name: "Invite the admin of Demo AG" });
    await user.type(within(dialog).getByLabelText(/sign-in name before/i), "chef");
    await user.type(within(dialog).getByLabelText(/full name/i), "Chef Person");
    await user.click(within(dialog).getByRole("button", { name: "Create invitation" }));

    const details = await screen.findByRole("dialog", { name: "Hand over these details" });
    expect(details).toHaveTextContent("chef@demo");
    expect(details).toHaveTextContent("WXYZ-1234-ABCD");
    expect(details).toHaveTextContent(/expires on .+ \(Europe\/Zurich\)\./);
  });

  it("suspend a company only after a confirmation", async () => {
    const user = userEvent.setup();
    const server = platformServer();
    renderApp("/platform/companies", server);

    await user.click(await screen.findByRole("button", { name: "Suspend: Demo AG" }));
    const dialog = await screen.findByRole("dialog", { name: "Suspend Demo AG?" });
    expect(server.requests.some((request) => request.url.endsWith("/suspend"))).toBe(false);
    await user.click(within(dialog).getByRole("button", { name: "Suspend" }));

    await waitFor(() =>
      expect(screen.getByRole("button", { name: "Resume: Demo AG" })).toBeInTheDocument(),
    );
  });

  it("stay out of reach for people who are not operators", async () => {
    const { router } = renderApp(
      "/platform/companies",
      fakeServer({ "GET /auth/session": () => json(200, employeeSession) }),
    );

    await waitFor(() => expect(router.state.location.pathname).toBe("/"));
  });
});
