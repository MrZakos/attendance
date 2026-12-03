import AccessTimeOutlined from "@mui/icons-material/AccessTimeOutlined";
import AdminPanelSettingsOutlined from "@mui/icons-material/AdminPanelSettingsOutlined";
import CalendarMonthOutlined from "@mui/icons-material/CalendarMonthOutlined";
import HomeOutlined from "@mui/icons-material/HomeOutlined";
import BusinessOutlined from "@mui/icons-material/BusinessOutlined";
import GroupsOutlined from "@mui/icons-material/GroupsOutlined";
import InfoOutlined from "@mui/icons-material/InfoOutlined";
import type { SvgIconComponent } from "@mui/icons-material";
import type { Role } from "../auth/session";

export type NavigationItem = {
  to: string;
  label:
    | "nav.clock"
    | "nav.timesheet"
    | "nav.team"
    | "nav.admin"
    | "nav.home"
    | "nav.companies"
    | "nav.about";
  icon: SvgIconComponent;
  roles?: readonly Role[];
  unless?: readonly Role[];
};

export const companyRoles: readonly Role[] = ["Employee", "Manager", "CompanyAdmin"];

const items: readonly NavigationItem[] = [
  { to: "/clock", label: "nav.clock", icon: AccessTimeOutlined, roles: ["Employee"] },
  { to: "/timesheet", label: "nav.timesheet", icon: CalendarMonthOutlined, roles: ["Employee"] },
  { to: "/team", label: "nav.team", icon: GroupsOutlined, roles: ["Manager", "CompanyAdmin"] },
  {
    to: "/admin",
    label: "nav.admin",
    icon: AdminPanelSettingsOutlined,
    roles: ["CompanyAdmin"],
  },
  {
    to: "/",
    label: "nav.home",
    icon: HomeOutlined,
    roles: ["Manager"],
    unless: ["Employee", "CompanyAdmin"],
  },
  {
    to: "/platform/companies",
    label: "nav.companies",
    icon: BusinessOutlined,
    roles: ["Operator"],
  },
  { to: "/about", label: "nav.about", icon: InfoOutlined },
];

export function navigationFor(held: readonly Role[]): NavigationItem[] {
  return items.filter(
    (item) =>
      (item.roles === undefined || item.roles.some((role) => held.includes(role))) &&
      !(item.unless ?? []).some((role) => held.includes(role)),
  );
}

export function activeItem(
  pathname: string,
  available: readonly NavigationItem[],
): NavigationItem | undefined {
  return available
    .toSorted((left, right) => right.to.length - left.to.length)
    .find((item) =>
      item.to === "/"
        ? pathname === "/"
        : pathname === item.to || pathname.startsWith(`${item.to}/`),
    );
}
