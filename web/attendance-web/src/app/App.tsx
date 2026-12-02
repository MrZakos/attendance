import createCache from "@emotion/cache";
import { CacheProvider } from "@emotion/react";
import CssBaseline from "@mui/material/CssBaseline";
import { ThemeProvider } from "@mui/material/styles";
import { QueryClientProvider } from "@tanstack/react-query";
import type { i18n } from "i18next";
import { useMemo } from "react";
import { I18nextProvider } from "react-i18next";
import type { createBrowserRouter } from "react-router";
import { RouterProvider } from "react-router/dom";
import { ReauthenticationProvider } from "../auth/reauthentication";
import { ServicesContext, type Services } from "./services";
import { theme } from "./theme";

export type AppProps = {
  services: Services;
  translations: i18n;
  router: ReturnType<typeof createBrowserRouter>;
  nonce: string | undefined;
};

export function App({ services, translations, router, nonce }: AppProps) {
  const styles = useMemo(() => createCache({ key: "css", nonce, prepend: true }), [nonce]);
  return (
    <CacheProvider value={styles}>
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <I18nextProvider i18n={translations}>
          <ServicesContext value={services}>
            <QueryClientProvider client={services.queryClient}>
              <ReauthenticationProvider>
                <RouterProvider router={router} />
              </ReauthenticationProvider>
            </QueryClientProvider>
          </ServicesContext>
        </I18nextProvider>
      </ThemeProvider>
    </CacheProvider>
  );
}
