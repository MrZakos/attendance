import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import {
  anonymousSession,
  antiforgeryTokens,
  employeeSession,
  enrolmentSession,
  fakeServer,
  json,
  problem,
  type FakeServer,
} from "../test/fakeServer";
import { renderApp } from "../test/renderApp";

function stepServer(first: "authenticator" | "enrol-mfa"): FakeServer & { codes: string[] } {
  let session: object = anonymousSession;
  const codes: string[] = [];
  const signedInWith = (expected: string, request: Request) =>
    request.json().then((body: { code?: string }) => {
      codes.push(body.code ?? "");
      if (body.code !== expected) {
        return problem(401, "invalid-credentials");
      }

      session = employeeSession;
      return json(200, { next: "signed-in" });
    });
  const server = fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "GET /auth/session": () => json(200, session),
    "POST /auth/sign-in": () => {
      if (first === "enrol-mfa") {
        session = enrolmentSession;
      }

      return json(200, { next: first });
    },
    "POST /auth/sign-in/authenticator": (request) => signedInWith("123456", request),
    "POST /auth/sign-in/recovery-code": (request) => signedInWith("ABCD-EFGH", request),
  });
  return { ...server, codes };
}

async function passwordStep(user: ReturnType<typeof userEvent.setup>) {
  await user.type(await screen.findByLabelText(/sign-in name/i), "admin@demo");
  await user.type(screen.getByLabelText(/^password/i), "Company-Tour-2026");
  await user.click(screen.getByRole("button", { name: "Sign in" }));
}

describe("the second sign-in step", () => {
  it("accepts the authenticator code, spaces and all, and finishes the sign-in", async () => {
    const user = userEvent.setup();
    const server = stepServer("authenticator");
    const { router } = renderApp("/sign-in?returnTo=%2Fabout", server);

    await passwordStep(user);
    await user.type(await screen.findByLabelText(/^code/i), "123 456");
    await user.click(screen.getByRole("button", { name: "Confirm" }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/about"));
    expect(server.codes).toEqual(["123456"]);
  });

  it("moves the focus to each new step, and back to the first field when starting again", async () => {
    const user = userEvent.setup();
    renderApp("/sign-in", stepServer("authenticator"));

    await passwordStep(user);
    const heading = await screen.findByRole("heading", {
      name: "Enter the code from your authenticator app",
    });
    await waitFor(() => expect(heading).toHaveFocus());

    await user.click(screen.getByRole("button", { name: "Start again" }));
    await waitFor(() => expect(screen.getByLabelText(/sign-in name/i)).toHaveFocus());
  });

  it("explains a refused code and lets the person start again", async () => {
    const user = userEvent.setup();
    renderApp("/sign-in", stepServer("authenticator"));

    await passwordStep(user);
    await user.type(await screen.findByLabelText(/^code/i), "000000");
    await user.click(screen.getByRole("button", { name: "Confirm" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The code is not correct, or more than 5 minutes have passed.",
    );
    await user.click(screen.getByRole("button", { name: "Start again" }));
    expect(await screen.findByLabelText(/^password/i)).toBeInTheDocument();
  });

  it("asks for six digits before sending a code", async () => {
    const user = userEvent.setup();
    const server = stepServer("authenticator");
    renderApp("/sign-in", server);

    await passwordStep(user);
    await user.type(await screen.findByLabelText(/^code/i), "12345");
    await user.click(screen.getByRole("button", { name: "Confirm" }));

    expect(await screen.findByText("Enter the 6-digit code.")).toBeInTheDocument();
    expect(server.codes).toEqual([]);
  });

  it("lets a recovery code stand in for the app", async () => {
    const user = userEvent.setup();
    const server = stepServer("authenticator");
    const { router } = renderApp("/sign-in", server);

    await passwordStep(user);
    await user.click(await screen.findByRole("button", { name: "Use a recovery code instead" }));
    await user.type(await screen.findByLabelText(/^recovery code/i), " ABCD-EFGH ");
    await user.click(screen.getByRole("button", { name: "Confirm" }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/"));
    expect(server.codes).toEqual(["ABCD-EFGH"]);
  });

  it("sends a person who must still set up a second step to the set-up page", async () => {
    const user = userEvent.setup();
    const { router } = renderApp("/sign-in", stepServer("enrol-mfa"));

    await passwordStep(user);

    await waitFor(() => expect(router.state.location.pathname).toBe("/enrol"));
    expect(
      await screen.findByRole("heading", { name: "Set up two-step sign-in" }),
    ).toBeInTheDocument();
  });
});
