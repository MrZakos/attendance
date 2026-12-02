import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { anonymousSession, employeeSession, fakeServer, json } from "../test/fakeServer";
import { renderApp } from "../test/renderApp";

const signedOut = () => fakeServer({ "GET /auth/session": () => json(200, anonymousSession) });
const employee = () => fakeServer({ "GET /auth/session": () => json(200, employeeSession) });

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

  it("greet a signed-in person with the company and times in the company's zone", async () => {
    renderApp("/", employee());

    expect(
      await screen.findByRole("heading", { name: "Welcome, Demo employee" }),
    ).toBeInTheDocument();
    expect(screen.getAllByText("Demo AG").length).toBeGreaterThan(0);
    expect(screen.getByText(/8:30\sAM/)).toBeInTheDocument();
    expect(
      screen.getByText("All times are shown in the time zone Europe/Zurich."),
    ).toBeInTheDocument();
  });

  it("switch language from the top bar", async () => {
    const user = userEvent.setup();
    renderApp("/", employee());

    await user.click(await screen.findByRole("button", { name: /^Language EN/ }));
    await user.click(within(screen.getByRole("menu")).getByRole("menuitem", { name: "Deutsch" }));

    expect(
      await screen.findByRole("heading", { name: "Willkommen, Demo employee" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /^Sprache DE/ })).toBeInTheDocument();
  });

  it("mark the current page in the navigation", async () => {
    renderApp("/about", employee());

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
