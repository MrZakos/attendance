import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import {
  antiforgeryTokens,
  employeeSession,
  fakeServer,
  json,
  noContent,
  problem,
} from "../test/fakeServer";
import { renderApp } from "../test/renderApp";

function accountServer() {
  let fresh = false;
  let removed = false;
  const server = fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "GET /auth/session": () => json(200, employeeSession),
    "GET /auth/passkeys": () =>
      json(
        200,
        removed ? [] : [{ id: "abc", name: "Passkey 1", createdAt: "2026-07-01T06:30:00Z" }],
      ),
    "DELETE /auth/passkeys/abc": () => {
      if (!fresh) {
        return problem(403, "reauthentication-required");
      }

      removed = true;
      return noContent();
    },
    "POST /auth/sign-in": () => {
      fresh = true;
      return json(200, { next: "signed-in" });
    },
  });
  return server;
}

async function removePasskey(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole("button", { name: "Remove Passkey 1" }));
  const confirm = await screen.findByRole("dialog", { name: "Remove the passkey Passkey 1?" });
  await user.click(within(confirm).getByRole("button", { name: "Remove" }));
}

describe("the account page", () => {
  it("asks the person to confirm it is them, then removes the passkey", async () => {
    const user = userEvent.setup();
    const server = accountServer();
    renderApp("/account", server);

    await removePasskey(user);
    const reauthentication = await screen.findByRole("dialog", { name: "Confirm it's you" });
    expect(within(reauthentication).getByLabelText(/sign-in name/i)).toHaveValue("employee@demo");
    await user.type(within(reauthentication).getByLabelText(/^password/i), "Staff-Tour-2026");
    await user.click(within(reauthentication).getByRole("button", { name: "Sign in" }));

    expect(await screen.findByText("No passkeys yet.")).toBeInTheDocument();
    await waitFor(() =>
      expect(screen.queryByRole("dialog", { name: "Confirm it's you" })).not.toBeInTheDocument(),
    );
    const deletes = server.requests.filter((request) => request.method === "DELETE");
    expect(deletes).toHaveLength(2);
  });

  it("leaves the passkey and says why when the person does not confirm", async () => {
    const user = userEvent.setup();
    const server = accountServer();
    renderApp("/account", server);

    await removePasskey(user);
    const reauthentication = await screen.findByRole("dialog", { name: "Confirm it's you" });
    await user.click(within(reauthentication).getByRole("button", { name: "Cancel" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Please confirm your sign-in again to do this.",
    );
    expect(screen.getByText("Passkey 1")).toBeInTheDocument();
    expect(server.requests.filter((request) => request.method === "DELETE")).toHaveLength(1);
  });

  it("offers an authenticator app when there is none", async () => {
    renderApp("/account", accountServer());

    expect(await screen.findByText("No authenticator app is set up.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Set up authenticator app" })).toHaveAttribute(
      "href",
      "/enrol?method=authenticator",
    );
  });
});
