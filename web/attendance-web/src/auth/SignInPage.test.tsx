import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import {
  anonymousSession,
  antiforgeryTokens,
  employeeSession,
  fakeServer,
  json,
  problem,
  type Handler,
} from "../test/fakeServer";
import { renderApp } from "../test/renderApp";

const demoAccounts = [
  { role: "Operator", signInName: "demo@platform", password: "Platform-Tour-2026" },
  { role: "CompanyAdmin", signInName: "admin@demo", password: "Company-Tour-2026" },
  { role: "Manager", signInName: "manager@demo", password: "Team-Tour-2026" },
  { role: "Employee", signInName: "employee@demo", password: "Staff-Tour-2026" },
];

function signInServer(answer: Handler) {
  let signedIn = false;
  return fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "GET /auth/session": () => json(200, signedIn ? employeeSession : anonymousSession),
    "POST /auth/sign-in": async (request) => {
      const response = await answer(request);
      const body: unknown = await response
        .clone()
        .json()
        .catch(() => undefined);
      signedIn =
        typeof body === "object" && body !== null && "next" in body && body.next === "signed-in";
      return response;
    },
  });
}

function demoServer(answer: Handler) {
  const server = signInServer(answer);
  server.routes["GET /auth/demo-accounts"] = () => json(200, demoAccounts);
  return server;
}

async function fillIn(name: string, password: string) {
  const user = userEvent.setup();
  if (name.length > 0) {
    await user.type(await screen.findByLabelText(/sign-in name/i), name);
  }

  if (password.length > 0) {
    await user.type(screen.getByLabelText(/^password/i), password);
  }

  await user.click(screen.getByRole("button", { name: "Sign in" }));
}

describe("the sign-in page", () => {
  it("asks for both fields before it sends anything", async () => {
    const server = signInServer(() => json(200, { next: "signed-in" }));
    renderApp("/sign-in", server);

    await fillIn("", "");

    expect(await screen.findByText("Enter your sign-in name.")).toBeInTheDocument();
    expect(screen.getByText("Enter your password.")).toBeInTheDocument();
    expect(server.requests.some((request) => request.method === "POST")).toBe(false);
  });

  it("explains wrong credentials without saying whether the account is locked", async () => {
    renderApp(
      "/sign-in",
      signInServer(() => problem(401, "invalid-credentials")),
    );

    await fillIn("employee@demo", "wrong");

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The sign-in name or password is not correct. After several failed attempts, sign-in is blocked for a few minutes.",
    );
  });

  it("says how long to wait after too many attempts", async () => {
    renderApp(
      "/sign-in",
      signInServer(() => problem(429, "rate-limited", { "Retry-After": "30" })),
    );

    await fillIn("employee@demo", "wrong");

    expect(await screen.findByRole("alert")).toHaveTextContent("Try again in 30 seconds.");
  });

  it("sends the trimmed name and returns to the page the person asked for", async () => {
    const server = signInServer(() => json(200, { next: "signed-in" }));
    const { router } = renderApp("/sign-in?returnTo=%2Fabout", server);

    await fillIn("  employee@demo ", "Staff-Tour-2026");

    await waitFor(() => expect(router.state.location.pathname).toBe("/about"));
    const signIn = server.requests.find((request) => request.url.endsWith("/auth/sign-in"));
    expect(await signIn?.json()).toEqual({
      signInName: "employee@demo",
      password: "Staff-Tour-2026",
    });
    expect(signIn?.headers.get("X-XSRF-TOKEN")).toBe("token-1");
  });

  it("moves on to the authenticator step when the account has one", async () => {
    renderApp(
      "/sign-in",
      signInServer(() => json(200, { next: "authenticator" })),
    );

    await fillIn("admin@demo", "Company-Tour-2026");

    expect(
      await screen.findByRole("heading", { name: "Enter the code from your authenticator app" }),
    ).toBeInTheDocument();
    expect(screen.queryByLabelText(/^password/i)).not.toBeInTheDocument();
  });

  it("reports a server error while reading the security token as a server error", async () => {
    const server = signInServer(() => json(200, { next: "signed-in" }));
    server.routes["GET /auth/antiforgery"] = () => problem(500, "server-error");
    renderApp("/sign-in", server);

    await fillIn("employee@demo", "Staff-Tour-2026");

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The server ran into an error. Please try again later.",
    );
    expect(server.requests.some((request) => request.url.endsWith("/auth/sign-in"))).toBe(false);
  });

  it("leads signed-out visitors to About, where the time services are credited", async () => {
    renderApp(
      "/sign-in",
      signInServer(() => json(200, { next: "signed-in" })),
    );

    expect(await screen.findByRole("link", { name: "About" })).toHaveAttribute("href", "/about");
  });

  it("offers one button per demo account while the demo is on", async () => {
    renderApp(
      "/sign-in",
      demoServer(() => json(200, { next: "signed-in" })),
    );

    expect(await screen.findByRole("heading", { name: "Demo accounts" })).toBeInTheDocument();
    expect(
      screen.getByText("Sign in with one click. Everyone shares these accounts."),
    ).toBeInTheDocument();
    const buttons = screen.getAllByRole("button", { name: /^Sign in as / });
    expect(buttons.map((button) => button.getAttribute("aria-label"))).toEqual([
      "Sign in as Platform operation",
      "Sign in as Administration",
      "Sign in as Team lead",
      "Sign in as Employee",
    ]);
    expect(buttons.map((button) => button.textContent)).toEqual([
      "Platform operation",
      "Administration",
      "Team lead",
      "Employee",
    ]);
  });

  it("signs in as the chosen demo account with one click and shows the name it used", async () => {
    const server = demoServer(() => json(200, { next: "signed-in" }));
    const { router } = renderApp("/sign-in?returnTo=%2Fabout", server);

    await userEvent
      .setup()
      .click(await screen.findByRole("button", { name: "Sign in as Team lead" }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/about"));
    const signIn = server.requests.find((request) => request.url.endsWith("/auth/sign-in"));
    expect(await signIn?.json()).toEqual({
      signInName: "manager@demo",
      password: "Team-Tour-2026",
    });
    expect(signIn?.headers.get("X-XSRF-TOKEN")).toBe("token-1");
  });

  it("puts the demo name in the field and keeps the usual message when a demo sign-in is refused", async () => {
    renderApp(
      "/sign-in",
      demoServer(() => problem(403, "account-inactive")),
    );

    await userEvent
      .setup()
      .click(await screen.findByRole("button", { name: "Sign in as Employee" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "This account is deactivated. Please contact your administration.",
    );
    expect(screen.getByLabelText(/sign-in name/i)).toHaveValue("employee@demo");
    expect(screen.getByLabelText(/^password/i)).toHaveValue("");
  });

  it("moves on to the code step when a visitor gave a demo account an authenticator", async () => {
    renderApp(
      "/sign-in",
      demoServer(() => json(200, { next: "authenticator" })),
    );

    await userEvent
      .setup()
      .click(await screen.findByRole("button", { name: "Sign in as Administration" }));

    expect(
      await screen.findByRole("heading", { name: "Enter the code from your authenticator app" }),
    ).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Demo accounts" })).not.toBeInTheDocument();
  });

  it("holds every button while a demo sign-in is under way", async () => {
    const pending: { answer?: (response: Response) => void } = {};
    renderApp(
      "/sign-in",
      demoServer(
        () =>
          new Promise<Response>((resolve) => {
            pending.answer = resolve;
          }),
      ),
    );

    await userEvent
      .setup()
      .click(await screen.findByRole("button", { name: "Sign in as Employee" }));

    await waitFor(() => {
      for (const button of screen.getAllByRole("button", { name: /^Sign in as / })) {
        expect(button).toBeDisabled();
      }
    });
    expect(screen.getByRole("button", { name: /^Signing in/ })).toBeDisabled();
    pending.answer?.(problem(401, "invalid-credentials"));
    expect(await screen.findByRole("alert")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Sign in as Employee" })).toBeEnabled();
  });

  it.each([
    ["while the demo is off", () => json(200, [])],
    ["when the list cannot be read", () => problem(400, "bad-request")],
  ])("shows no demo accounts %s", async (_, answer: Handler) => {
    const server = signInServer(() => json(200, { next: "signed-in" }));
    server.routes["GET /auth/demo-accounts"] = answer;
    renderApp("/sign-in", server);

    expect(await screen.findByRole("heading", { name: "Sign in" })).toBeInTheDocument();
    await waitFor(() =>
      expect(server.requests.some((request) => request.url.endsWith("/auth/demo-accounts"))).toBe(
        true,
      ),
    );
    expect(screen.queryByRole("heading", { name: "Demo accounts" })).not.toBeInTheDocument();
    expect(screen.queryAllByRole("button", { name: /^Sign in as / })).toHaveLength(0);
  });

  it("names the demo accounts in German", async () => {
    renderApp(
      "/sign-in",
      demoServer(() => json(200, { next: "signed-in" })),
      "de-CH",
    );

    expect(await screen.findByRole("heading", { name: "Demo-Konten" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Anmelden als Teamleitung" })).toHaveTextContent(
      "Teamleitung",
    );
    expect(
      screen.getByRole("button", { name: "Anmelden als Plattformbetrieb" }),
    ).toBeInTheDocument();
  });

  it("speaks German when asked", async () => {
    renderApp(
      "/sign-in",
      signInServer(() => json(200, { next: "signed-in" })),
      "de-CH",
    );

    expect(await screen.findByRole("heading", { name: "Anmelden" })).toBeInTheDocument();
    expect(screen.getByLabelText(/Anmeldename/)).toBeInTheDocument();
  });
});
