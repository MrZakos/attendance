import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter } from "react-router";
import { describe, expect, it } from "vitest";
import { App } from "../app/App";
import { createServices } from "../app/services";
import { createI18n } from "../i18n";
import {
  antiforgeryTokens,
  employeeSession,
  fakeServer,
  json,
  testOrigin,
  type FakeServer,
} from "../test/fakeServer";
import { useReauthenticate } from "./reauthentication";
import { useSession } from "./session";

const asked: Promise<boolean>[] = [];

function Ask() {
  const reauthenticate = useReauthenticate();
  const { data } = useSession();
  if (data === undefined) {
    return null;
  }

  return (
    <>
      <button type="button" onClick={() => void asked.push(reauthenticate())}>
        Ask once
      </button>
      <button type="button" onClick={() => void asked.push(reauthenticate(), reauthenticate())}>
        Ask twice
      </button>
    </>
  );
}

function renderAsk(server: FakeServer) {
  asked.length = 0;
  const router = createMemoryRouter([{ path: "/", element: <Ask /> }]);
  render(
    <App
      services={createServices(testOrigin, server.send)}
      translations={createI18n("en")}
      router={router}
      nonce={undefined}
    />,
  );
}

describe("asking a person to confirm it is them", () => {
  it("shares one dialog between changes that ask at the same time", async () => {
    const user = userEvent.setup();
    renderAsk(fakeServer({ "GET /auth/session": () => json(200, employeeSession) }));

    await user.click(await screen.findByRole("button", { name: "Ask twice" }));

    expect(await screen.findAllByRole("dialog", { name: "Confirm it's you" })).toHaveLength(1);
    await user.click(screen.getByRole("button", { name: "Cancel" }));
    await expect(Promise.all(asked)).resolves.toEqual([false, false]);
  });

  it("ignores a sign-in that finishes after its dialog was closed", async () => {
    const user = userEvent.setup();
    const pending: { answer?: (response: Response) => void } = {};
    const server = fakeServer({
      "GET /auth/antiforgery": antiforgeryTokens(),
      "GET /auth/session": () => json(200, employeeSession),
      "POST /auth/sign-in": () =>
        new Promise<Response>((resolve) => {
          pending.answer = resolve;
        }),
    });
    const sessionReads = () =>
      server.requests.filter((request) => request.url.endsWith("/auth/session")).length;
    renderAsk(server);

    await user.click(await screen.findByRole("button", { name: "Ask once" }));
    const first = await screen.findByRole("dialog", { name: "Confirm it's you" });
    await user.type(within(first).getByLabelText(/^password/i), "Staff-Tour-2026");
    await user.click(within(first).getByRole("button", { name: "Sign in" }));
    await waitFor(() => expect(pending.answer).toBeDefined());
    await user.click(within(first).getByRole("button", { name: "Cancel" }));
    await expect(asked[0]).resolves.toBe(false);

    await user.click(screen.getByRole("button", { name: "Ask once" }));
    const second = await screen.findByRole("dialog", { name: "Confirm it's you" });
    const before = sessionReads();
    pending.answer?.(json(200, { next: "signed-in" }));

    await waitFor(() => expect(sessionReads()).toBeGreaterThan(before + 1));
    expect(second).toBeInTheDocument();
    expect(within(second).getByLabelText(/^password/i)).toHaveValue("");
  });

  it("never offers the demo accounts, because the person is already known", async () => {
    const user = userEvent.setup();
    const server = fakeServer({
      "GET /auth/session": () => json(200, employeeSession),
      "GET /auth/demo-accounts": () =>
        json(200, [{ role: "Employee", signInName: "employee@demo", password: "Staff-Tour-2026" }]),
    });
    renderAsk(server);

    await user.click(await screen.findByRole("button", { name: "Ask once" }));
    const dialog = await screen.findByRole("dialog", { name: "Confirm it's you" });

    expect(within(dialog).getByLabelText(/^password/i)).toBeInTheDocument();
    expect(within(dialog).queryByRole("button", { name: /^Sign in as / })).not.toBeInTheDocument();
    expect(server.requests.some((request) => request.url.endsWith("/auth/demo-accounts"))).toBe(
      false,
    );
  });
});
