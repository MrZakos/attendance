import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { leavePage } from "../app/leavePage";
import {
  antiforgeryTokens,
  employeeSession,
  fakeServer,
  json,
  noContent,
  problem,
} from "../test/fakeServer";
import { renderApp } from "../test/renderApp";
import type * as Webauthn from "./webauthn";

vi.mock("./webauthn", async (importOriginal) => ({
  ...(await importOriginal<typeof Webauthn>()),
  passkeysSupported: () => true,
  signWithPasskey: () => Promise.resolve({ id: "credential" }),
}));

vi.mock("../app/leavePage", () => ({ leavePage: vi.fn<(path: string) => void>() }));

const someoneElse = { ...employeeSession, userId: "0d6b9a52-3f0e-4c3a-8e2a-5b1f7c9d4e21" };

function passkeyServer(owner: typeof employeeSession) {
  let session = employeeSession;
  let confirmed = false;
  return fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "GET /auth/session": () => json(200, session),
    "GET /auth/passkeys": () =>
      json(200, [{ id: "abc", name: "Passkey 1", createdAt: "2026-07-01T06:30:00Z" }]),
    "DELETE /auth/passkeys/abc": () =>
      confirmed ? noContent() : problem(403, "reauthentication-required"),
    "POST /auth/passkey/request-options": () => json(200, { challenge: "Y2hhbGxlbmdl" }),
    "POST /auth/sign-in/passkey": () => {
      session = owner;
      confirmed = true;
      return json(200, { next: "signed-in" });
    },
  });
}

async function confirmWithPasskey() {
  const user = userEvent.setup();
  await user.click(await screen.findByRole("button", { name: "Remove Passkey 1" }));
  const confirm = await screen.findByRole("dialog", { name: "Remove the passkey Passkey 1?" });
  await user.click(within(confirm).getByRole("button", { name: "Remove" }));
  const dialog = await screen.findByRole("dialog", { name: "Confirm it's you" });
  await user.click(within(dialog).getByRole("button", { name: "Sign in with a passkey instead" }));
  await user.click(await within(dialog).findByRole("button", { name: "Use passkey" }));
}

describe("confirming with a passkey", () => {
  afterEach(() => {
    vi.mocked(leavePage).mockClear();
  });

  it("retries the change when the passkey is the same person's", async () => {
    const server = passkeyServer(employeeSession);
    renderApp("/account", server);

    await confirmWithPasskey();

    await waitFor(() =>
      expect(server.requests.filter((request) => request.method === "DELETE")).toHaveLength(2),
    );
    expect(leavePage).not.toHaveBeenCalled();
  });

  it("starts the app over when the passkey belongs to someone else", async () => {
    const server = passkeyServer(someoneElse);
    renderApp("/account", server);

    await confirmWithPasskey();

    await waitFor(() => expect(leavePage).toHaveBeenCalledWith("/"));
    expect(server.requests.filter((request) => request.method === "DELETE")).toHaveLength(1);
  });
});
