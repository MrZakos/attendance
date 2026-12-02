import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import {
  anonymousSession,
  antiforgeryTokens,
  fakeServer,
  json,
  noContent,
  problem,
  type Handler,
} from "../test/fakeServer";
import { renderApp } from "../test/renderApp";

function activationServer(answer: Handler) {
  return fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "GET /auth/session": () => json(200, anonymousSession),
    "POST /auth/activate": answer,
  });
}

async function fillIn(password: string, repeat: string) {
  const user = userEvent.setup();
  await user.type(await screen.findByLabelText(/sign-in name/i), "anna@muster");
  await user.type(screen.getByLabelText(/activation code/i), "ABCD-EFGH-IJKL");
  await user.type(screen.getByLabelText(/^new password/i), password);
  await user.type(screen.getByLabelText(/^repeat the password/i), repeat);
  await user.click(screen.getByRole("button", { name: "Activate" }));
}

describe("activating an account", () => {
  it("checks the two passwords before sending anything", async () => {
    const server = activationServer(() => noContent());
    renderApp("/activate", server);

    await fillIn("Violet-Lantern-Harbour-48", "Violet-Lantern-Harbour-49");

    expect(await screen.findByText("The two passwords are not the same.")).toBeInTheDocument();
    expect(server.requests.some((request) => request.method === "POST")).toBe(false);
  });

  it("asks for at least 12 characters", async () => {
    renderApp(
      "/activate",
      activationServer(() => noContent()),
    );

    await fillIn("short-1", "short-1");

    expect(await screen.findByText("Use at least 12 characters.")).toBeInTheDocument();
  });

  it("names each password rule the server refused", async () => {
    renderApp(
      "/activate",
      activationServer(() =>
        json(400, {
          status: 400,
          code: "password-rejected",
          errors: { password: ["PasswordTooCommon", "PasswordContainsName", "SomethingNew"] },
        }),
      ),
    );

    await fillIn("Password-12345", "Password-12345");

    const help = await screen.findByText(/This password is too common/);
    expect(help).toHaveTextContent("The password must not contain your sign-in name.");
    expect(help).toHaveTextContent("The password does not meet the rules.");
    expect(screen.getByLabelText(/^new password/i)).toHaveFocus();
    expect(screen.getByLabelText(/^new password/i)).toHaveAccessibleDescription(
      /This password is too common/,
    );
  });

  it("explains a wrong or expired code", async () => {
    renderApp(
      "/activate",
      activationServer(() => problem(400, "activation-code-invalid")),
    );

    await fillIn("Violet-Lantern-Harbour-48", "Violet-Lantern-Harbour-48");

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The sign-in name or activation code is not valid, or the code has expired.",
    );
  });

  it("confirms the activation and leads to sign-in", async () => {
    const server = activationServer(() => noContent());
    renderApp("/activate", server);

    await fillIn("Violet-Lantern-Harbour-48", "Violet-Lantern-Harbour-48");

    expect(await screen.findByText(/Your account is active/)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Go to sign-in" })).toHaveAttribute("href", "/sign-in");
    const sent = server.requests.find((request) => request.url.endsWith("/auth/activate"));
    expect(await sent?.json()).toEqual({
      signInName: "anna@muster",
      code: "ABCD-EFGH-IJKL",
      password: "Violet-Lantern-Harbour-48",
    });
  });
});
