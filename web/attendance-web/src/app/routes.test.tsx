import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import {
  anonymousSession,
  antiforgeryTokens,
  adminSession,
  employeeSession,
  fakeServer,
  managerSession,
  json,
  problem,
} from "../test/fakeServer";
import { renderApp } from "../test/renderApp";

const signedOut = () => fakeServer({ "GET /auth/session": () => json(200, anonymousSession) });
const admin = () => fakeServer({ "GET /auth/session": () => json(200, adminSession) });

describe("the app's pages", () => {
  it("send a signed-out visitor to sign-in, keeping the way back", async () => {
    const { router } = renderApp("/?view=week", signedOut());

    await waitFor(() => expect(router.state.location.pathname).toBe("/sign-in"));
    expect(router.state.location.search).toBe("?returnTo=%2F%3Fview%3Dweek");
  });

  it("show About to everyone, with the time.now credit link", async () => {
    renderApp("/about", signedOut());

    const credit = await screen.findByRole("link", { name: "World Time API by Time.Now" });
    expect(credit).toHaveAttribute("href", "https://time.now");
  });

  it("answer unknown paths with a page that leads back", async () => {
    renderApp("/no/such/page", signedOut());

    expect(await screen.findByRole("heading", { name: "Page not found" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Go to the overview" })).toHaveAttribute("href", "/");
  });

  it("send an employee to the clock, with the clock and the timesheet in the navigation", async () => {
    const { router } = renderApp(
      "/",
      fakeServer({
        "GET /auth/session": () => json(200, employeeSession),
        "GET /api/v1/me/status": () =>
          json(200, {
            state: "Out",
            since: null,
            openShift: null,
            flaggedShifts: [],
            timeZone: "Europe/Zurich",
          }),
      }),
    );

    await waitFor(() => expect(router.state.location.pathname).toBe("/clock"));
    const navigation = await screen.findByRole("navigation", { name: "Main navigation" });
    expect(within(navigation).getByRole("link", { name: /Clock/ })).toHaveAttribute(
      "aria-current",
      "page",
    );
    expect(within(navigation).getByRole("link", { name: /Timesheet/ })).toBeInTheDocument();
    expect(within(navigation).queryByRole("link", { name: /Overview/ })).not.toBeInTheDocument();
  });

  it("give a team lead the team pages beside the clock, opening on who is present", async () => {
    const { router } = renderApp(
      "/team",
      fakeServer({
        "GET /auth/session": () => json(200, managerSession),
        "GET /api/v1/attendance/people": () => json(200, { teams: [], people: [] }),
        "GET /api/v1/attendance/presence": () =>
          json(200, { people: [], timeZone: "Europe/Zurich" }),
      }),
    );

    await waitFor(() => expect(router.state.location.pathname).toBe("/team/presence"));
    const navigation = await screen.findByRole("navigation", { name: "Main navigation" });
    expect(within(navigation).getByRole("link", { name: /Team/ })).toHaveAttribute(
      "aria-current",
      "page",
    );
    expect(within(navigation).getByRole("link", { name: /Clock/ })).toBeInTheDocument();
    const pages = await screen.findByRole("navigation", { name: "Team pages" });
    expect(within(pages).getByRole("tab", { name: "Present" })).toHaveAttribute(
      "aria-current",
      "page",
    );
    expect(await screen.findByText("No one is clocked in right now.")).toBeVisible();
  });

  it("keep the team pages from an employee who leads no team", async () => {
    const { router } = renderApp(
      "/team/shifts",
      fakeServer({
        "GET /auth/session": () => json(200, employeeSession),
        "GET /api/v1/me/status": () =>
          json(200, {
            state: "Out",
            since: null,
            openShift: null,
            flaggedShifts: [],
            timeZone: "Europe/Zurich",
          }),
      }),
    );

    await waitFor(() => expect(router.state.location.pathname).toBe("/clock"));
    const navigation = await screen.findByRole("navigation", { name: "Main navigation" });
    expect(within(navigation).queryByRole("link", { name: /Team/ })).not.toBeInTheDocument();
  });

  it("greet a signed-in person with the company and times in the company's zone", async () => {
    renderApp("/", admin());

    expect(await screen.findByRole("heading", { name: "Welcome, Demo admin" })).toBeInTheDocument();
    expect(screen.getAllByText("Demo AG").length).toBeGreaterThan(0);
    expect(screen.getByText(/8:30\sAM/)).toBeInTheDocument();
    expect(
      screen.getByText("All times are shown in the time zone Europe/Zurich."),
    ).toBeInTheDocument();
  });

  it("switch language from the top bar", async () => {
    const user = userEvent.setup();
    renderApp("/", admin());

    await user.click(await screen.findByRole("button", { name: /^Language EN/ }));
    await user.click(within(screen.getByRole("menu")).getByRole("menuitem", { name: "Deutsch" }));

    expect(
      await screen.findByRole("heading", { name: "Willkommen, Demo admin" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /^Sprache DE/ })).toBeInTheDocument();
  });

  it("move the navigation's mark when the person goes to another page", async () => {
    const user = userEvent.setup();
    renderApp("/", admin());

    const navigation = await screen.findByRole("navigation", { name: "Main navigation" });
    await user.click(within(navigation).getByRole("link", { name: /About/ }));

    expect(await screen.findByRole("heading", { name: "About Attendance" })).toBeInTheDocument();
    expect(within(navigation).getByRole("link", { name: /About/ })).toHaveAttribute(
      "aria-current",
      "page",
    );
    expect(within(navigation).getByRole("link", { name: /Overview/ })).not.toHaveAttribute(
      "aria-current",
    );
  });

  it("keep a person signed in, and say so, when signing out fails", async () => {
    const user = userEvent.setup();
    renderApp(
      "/",
      fakeServer({
        "GET /auth/session": () => json(200, adminSession),
        "GET /auth/antiforgery": antiforgeryTokens(),
        "POST /auth/sign-out": () => problem(503, "service-unavailable"),
      }),
    );

    await user.click(await screen.findByRole("button", { name: "Account of Demo admin" }));
    await user.click(screen.getByRole("menuitem", { name: "Sign out" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The service is unavailable right now. Please try again in a moment.",
    );
    expect(screen.getByRole("heading", { name: "Welcome, Demo admin" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Close" })).toBeInTheDocument();
  });

  it("mark the current page in the navigation", async () => {
    renderApp("/about", admin());

    const navigation = await screen.findByRole("navigation", { name: "Main navigation" });
    expect(within(navigation).getByRole("link", { name: /About/ })).toHaveAttribute(
      "aria-current",
      "page",
    );
    expect(within(navigation).getByRole("link", { name: /Overview/ })).not.toHaveAttribute(
      "aria-current",
    );
  });
});
