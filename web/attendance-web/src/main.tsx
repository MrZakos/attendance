import "@fontsource/roboto/400.css";
import "@fontsource/roboto/500.css";
import "@fontsource/roboto/700.css";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { createBrowserRouter } from "react-router";
import { App } from "./app/App";
import { cspNonce } from "./app/csp";
import { routes } from "./app/routes";
import { createServices } from "./app/services";
import { createI18n } from "./i18n";
import {
  browserStorage,
  preferredLanguage,
  rememberLanguage,
  storedLanguage,
} from "./i18n/language";

const container = document.getElementById("root");
if (container === null) {
  throw new Error("The page has no element with the id root.");
}

const storage = browserStorage();
const language = preferredLanguage(storedLanguage(storage), navigator.languages);
document.documentElement.lang = language;
const translations = createI18n(language, (changed) => {
  document.documentElement.lang = changed;
  rememberLanguage(storage, changed);
});

createRoot(container).render(
  <StrictMode>
    <App
      services={createServices(window.location.origin)}
      translations={translations}
      router={createBrowserRouter(routes)}
      nonce={cspNonce(document)}
    />
  </StrictMode>,
);
