import type { RouteObject } from "react-router";
import { AccountPage } from "../auth/AccountPage";
import { ActivatePage } from "../auth/ActivatePage";
import { EnrolPage } from "../auth/EnrolPage";
import { RequireRole, RequireSession } from "../auth/RequireSession";
import { SignInPage } from "../auth/SignInPage";
import { AppShell } from "../layout/AppShell";
import { AboutPage } from "../pages/AboutPage";
import { ErrorPage } from "../pages/ErrorPage";
import { HomePage } from "../pages/HomePage";
import { NotFoundPage } from "../pages/NotFoundPage";
import { CompaniesPage } from "../platform/CompaniesPage";

export const routes: RouteObject[] = [
  {
    element: <AppShell />,
    errorElement: <ErrorPage />,
    children: [
      { path: "sign-in", element: <SignInPage /> },
      { path: "activate", element: <ActivatePage /> },
      { path: "about", element: <AboutPage /> },
      {
        element: <RequireSession allowEnrolment />,
        children: [{ path: "enrol", element: <EnrolPage /> }],
      },
      {
        element: <RequireSession />,
        children: [
          { index: true, element: <HomePage /> },
          { path: "account", element: <AccountPage /> },
          {
            element: <RequireRole needs="Operator" />,
            children: [{ path: "platform/companies", element: <CompaniesPage /> }],
          },
        ],
      },
      { path: "*", element: <NotFoundPage /> },
    ],
  },
];
