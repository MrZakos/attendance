import { screen, waitFor } from "@testing-library/react";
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

function enrolmentServer() {
  let enrolled = false;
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
      const { code } = await readBody(request);
      if (code !== "654321") {
        return problem(400, "second-factor-invalid");
      }

      enrolled = true;
      return json(200, { recoveryCodes: codes });
    },
  });
}

describe("setting up two-step sign-in", () => {
  it("is where a person who still needs a second step lands", async () => {
    const { router } = renderApp("/", enrolmentServer());

    await waitFor(() => expect(router.state.location.pathname).toBe("/enrol"));
  });

  it("turns on the authenticator app and shows the recovery codes once", async () => {
    const user = userEvent.setup();
    const { router } = renderApp("/enrol", enrolmentServer());

    await user.click(await screen.findByRole("button", { name: "Set up" }));
    expect(
      await screen.findByRole("img", { name: "QR code for your authenticator app" }),
    ).toBeInTheDocument();
    expect(screen.getByText("ABCD EFGH IJKL MNOP")).toBeInTheDocument();
    await user.type(screen.getByLabelText(/code from the app/i), "000000");
    await user.click(screen.getByRole("button", { name: "Turn on" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("The code is not correct.");

    await user.clear(screen.getByLabelText(/code from the app/i));
    await user.type(screen.getByLabelText(/code from the app/i), "654 321");
    await user.click(screen.getByRole("button", { name: "Turn on" }));

    const list = await screen.findByRole("list", { name: "Recovery codes" });
    expect(list).toHaveTextContent(codes.join(""));
    const done = screen.getByRole("button", { name: "Continue" });
    expect(done).toBeDisabled();
    await user.click(screen.getByLabelText("I have stored the codes"));
    await user.click(done);

    await waitFor(() => expect(router.state.location.pathname).toBe("/"));
  });
});
