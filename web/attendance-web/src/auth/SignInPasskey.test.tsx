import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import {
  anonymousSession,
  antiforgeryTokens,
  employeeSession,
  fakeServer,
  json,
  problem,
} from "../test/fakeServer";
import { renderApp } from "../test/renderApp";
import type * as Webauthn from "./webauthn";

vi.mock("./webauthn", async (importOriginal) => ({
  ...(await importOriginal<typeof Webauthn>()),
  passkeysSupported: () => true,
  signWithPasskey: () => Promise.resolve({ id: "credential" }),
}));

describe("signing in with a passkey", () => {
  it("needs no password", async () => {
    const user = userEvent.setup();
    let session: object = anonymousSession;
    const { router } = renderApp(
      "/sign-in",
      fakeServer({
        "GET /auth/antiforgery": antiforgeryTokens(),
        "GET /auth/session": () => json(200, session),
        "POST /auth/passkey/request-options": () => json(200, { challenge: "Y2hhbGxlbmdl" }),
        "POST /auth/sign-in/passkey": () => {
          session = employeeSession;
          return json(200, { next: "signed-in" });
        },
      }),
    );

    await user.click(await screen.findByRole("button", { name: "Sign in with a passkey instead" }));
    const heading = await screen.findByRole("heading", { name: "Confirm with your passkey" });
    await waitFor(() => expect(heading).toHaveFocus());
    await user.click(screen.getByRole("button", { name: "Use passkey" }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/"));
  });

  it("cannot be started while a password is being checked", async () => {
    const user = userEvent.setup();
    const pending: { answer?: (response: Response) => void } = {};
    renderApp(
      "/sign-in",
      fakeServer({
        "GET /auth/antiforgery": antiforgeryTokens(),
        "GET /auth/session": () => json(200, anonymousSession),
        "POST /auth/sign-in": () =>
          new Promise<Response>((resolve) => {
            pending.answer = resolve;
          }),
      }),
    );

    await user.type(await screen.findByLabelText(/sign-in name/i), "employee@demo");
    await user.type(screen.getByLabelText(/^password/i), "Staff-Tour-2026");
    await user.click(screen.getByRole("button", { name: "Sign in" }));

    const passkey = screen.getByRole("button", { name: "Sign in with a passkey instead" });
    await waitFor(() => expect(passkey).toBeDisabled());
    pending.answer?.(problem(401, "invalid-credentials"));
    await waitFor(() => expect(passkey).toBeEnabled());
  });
});
