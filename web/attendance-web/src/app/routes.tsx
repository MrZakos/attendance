import { Navigate, type RouteObject } from "react-router";
import { AuditPage } from "../admin/AuditPage";
import { EmployeePage } from "../admin/EmployeePage";
import { EmployeesPage } from "../admin/EmployeesPage";
import { ImportPage } from "../admin/ImportPage";
import { PayrollPage } from "../admin/PayrollPage";
import { SettingsPage } from "../admin/SettingsPage";
import { TeamsPage } from "../admin/TeamsPage";
import { AccountPage } from "../auth/AccountPage";
import { ActivatePage } from "../auth/ActivatePage";
import { EnrolPage } from "../auth/EnrolPage";
import { RequireRole, RequireSession } from "../auth/RequireSession";
import { SignInPage } from "../auth/SignInPage";
import { ClockPage } from "../clock/ClockPage";
import { ShiftHistoryPage } from "../clock/ShiftHistoryPage";
import { TimesheetPage } from "../clock/TimesheetPage";
import { AppShell } from "../layout/AppShell";
import { AboutPage } from "../pages/AboutPage";
import { ErrorPage } from "../pages/ErrorPage";
import { HomePage } from "../pages/HomePage";
import { NotFoundPage } from "../pages/NotFoundPage";
import { CompaniesPage } from "../platform/CompaniesPage";
import { PresencePage } from "../team/PresencePage";
import { TeamShiftsPage } from "../team/TeamShiftsPage";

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
          { path: "shifts/:id", element: <ShiftHistoryPage /> },
          {
            element: <RequireRole needs="Employee" />,
            children: [
              { path: "clock", element: <ClockPage /> },
              { path: "timesheet", element: <TimesheetPage /> },
            ],
          },
          {
            element: <RequireRole needs={["Manager", "CompanyAdmin"]} />,
            children: [
              { path: "team", element: <Navigate to="/team/presence" replace /> },
              { path: "team/presence", element: <PresencePage /> },
              { path: "team/shifts", element: <TeamShiftsPage /> },
            ],
          },
          {
            element: <RequireRole needs="CompanyAdmin" />,
            children: [
              { path: "admin", element: <Navigate to="/admin/employees" replace /> },
              { path: "admin/employees", element: <EmployeesPage /> },
              { path: "admin/employees/:id", element: <EmployeePage /> },
              { path: "admin/teams", element: <TeamsPage /> },
              { path: "admin/import", element: <ImportPage /> },
              { path: "admin/payroll", element: <PayrollPage /> },
              { path: "admin/audit", element: <AuditPage /> },
              { path: "admin/settings", element: <SettingsPage /> },
            ],
          },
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
