import { render } from "@testing-library/react";
import { createMemoryRouter } from "react-router";
import { App } from "../app/App";
import { routes } from "../app/routes";
import { createServices } from "../app/services";
import { createI18n } from "../i18n";
import type { Language } from "../i18n/resources";
import { testOrigin, type FakeServer } from "./fakeServer";

export function renderApp(path: string, server: FakeServer, language: Language = "en") {
  const router = createMemoryRouter(routes, { initialEntries: [path] });
  const services = createServices(testOrigin, server.send);
  render(
    <App
      services={services}
      translations={createI18n(language)}
      router={router}
      nonce={undefined}
    />,
  );
  return { router, services };
}
