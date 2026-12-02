import type { RouteObject } from "react-router";
import { RequireSession } from "../auth/RequireSession";
import { SignInPage } from "../auth/SignInPage";
import { AppShell } from "../layout/AppShell";
import { AboutPage } from "../pages/AboutPage";
import { ErrorPage } from "../pages/ErrorPage";
import { HomePage } from "../pages/HomePage";
import { NotFoundPage } from "../pages/NotFoundPage";

export const routes: RouteObject[] = [
  {
    element: <AppShell />,
    errorElement: <ErrorPage />,
    children: [
      { path: "sign-in", element: <SignInPage /> },
      { path: "about", element: <AboutPage /> },
      {
        element: <RequireSession />,
        children: [{ index: true, element: <HomePage /> }],
      },
      { path: "*", element: <NotFoundPage /> },
    ],
  },
];
