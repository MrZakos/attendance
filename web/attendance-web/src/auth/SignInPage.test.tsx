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
