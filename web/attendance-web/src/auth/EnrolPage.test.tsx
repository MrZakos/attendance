import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import {
  antiforgeryTokens,
  employeeSession,
  enrolmentSession,
  fakeServer,
  json,
  problem,
  readBody,
} from "../test/fakeServer";
import { renderApp } from "../test/renderApp";

const codes = ["AAAA-1111", "BBBB-2222", "CCCC-3333"];

function enrolmentServer({ signInLapsed = false } = {}) {
  let enrolled = false;
  let lapsed = signInLapsed;
  return fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "GET /auth/session": () => json(200, enrolled ? employeeSession : enrolmentSession),
    "POST /auth/mfa/authenticator": () =>
      json(200, {
        sharedKey: "abcd efgh ijkl mnop",
        authenticatorUri:
          "otpauth://totp/Attendance:admin%40demo?secret=ABCDEFGHIJKLMNOP&issuer=Attendance&digits=6",
      }),
    "POST /auth/mfa/authenticator/enable": async (request) => {
      if (lapsed) {
        return problem(403, "reauthentication-required");
      }

      const { code } = await readBody(request);
      if (code !== "654321") {
        return problem(400, "second-factor-invalid");
      }

      enrolled = true;
      return json(200, { recoveryCodes: codes });
    },
    "POST /auth/sign-in": () => {
      lapsed = false;
      return json(200, { next: "enrol-mfa" });
    },
  });
}

async function startAuthenticator(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole("button", { name: "Set up" }));
  const heading = await screen.findByRole("heading", { name: "Authenticator app" });
  await waitFor(() => expect(heading).toHaveFocus());
}

describe("setting up two-step sign-in", () => {
  it("is where a person who still needs a second step lands", async () => {
    const { router } = renderApp("/", enrolmentServer());

    await waitFor(() => expect(router.state.location.pathname).toBe("/enrol"));
  });

  it("turns on the authenticator app and shows the recovery codes once", async () => {
    const user = userEvent.setup();
    const server = enrolmentServer();
    const { router } = renderApp("/enrol", server);

    await startAuthenticator(user);
    expect(
      screen.getByRole("img", { name: "QR code for your authenticator app" }),
    ).toBeInTheDocument();
    expect(screen.getByText("ABCD EFGH IJKL MNOP")).toBeInTheDocument();
    await user.type(screen.getByLabelText(/code from the app/i), "000000");
    await user.click(screen.getByRole("button", { name: "Turn on" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("The code is not correct.");

    await user.clear(screen.getByLabelText(/code from the app/i));
    await user.type(screen.getByLabelText(/code from the app/i), "65 43 21");
    await user.click(screen.getByRole("button", { name: "Turn on" }));

    const list = await screen.findByRole("list", { name: "Recovery codes" });
    expect(list).toHaveTextContent(codes.join(""));
    await waitFor(() =>
      expect(screen.getByRole("heading", { name: "Your recovery codes" })).toHaveFocus(),
    );
    const done = screen.getByRole("button", { name: "Continue" });
    expect(done).toBeDisabled();
    await user.click(screen.getByLabelText("I have stored the codes"));
    await user.click(done);

    await waitFor(() => expect(router.state.location.pathname).toBe("/"));
    const enables = server.requests.filter((request) =>
      request.url.endsWith("/auth/mfa/authenticator/enable"),
    );
    expect(await enables.at(-1)?.json()).toEqual({ code: "654321" });
  });

  it("turns on the app after the person confirms a sign-in that has grown too old", async () => {
    const user = userEvent.setup();
    renderApp("/enrol", enrolmentServer({ signInLapsed: true }));

    await startAuthenticator(user);
    await user.type(screen.getByLabelText(/code from the app/i), "654321");
    await user.click(screen.getByRole("button", { name: "Turn on" }));
    const dialog = await screen.findByRole("dialog", { name: "Confirm it's you" });
    expect(within(dialog).getByLabelText(/sign-in name/i)).toHaveValue("admin@demo");
    await user.type(within(dialog).getByLabelText(/^password/i), "Company-Tour-2026");
    await user.click(within(dialog).getByRole("button", { name: "Sign in" }));

    expect(await screen.findByRole("list", { name: "Recovery codes" })).toBeInTheDocument();
  });

  it("sends a person who needs no further step home", async () => {
    const { router } = renderApp(
      "/enrol",
      fakeServer({ "GET /auth/session": () => json(200, employeeSession) }),
    );

    await waitFor(() => expect(router.state.location.pathname).toBe("/"));
  });

  it("sends a person who has an authenticator app back to the account page", async () => {
    const { router } = renderApp(
      "/enrol?method=authenticator",
      fakeServer({
        "GET /auth/session": () =>
          json(200, { ...employeeSession, mfaEnrolled: true, authenticatorEnabled: true }),
      }),
    );

    await waitFor(() => expect(router.state.location.pathname).toBe("/account"));
  });
});
