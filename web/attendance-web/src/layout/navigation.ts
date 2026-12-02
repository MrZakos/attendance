import HomeOutlined from "@mui/icons-material/HomeOutlined";
import InfoOutlined from "@mui/icons-material/InfoOutlined";
import type { SvgIconComponent } from "@mui/icons-material";
import type { Role } from "../auth/session";

export type NavigationItem = {
  to: string;
  label: "nav.home" | "nav.about";
  icon: SvgIconComponent;
  roles?: readonly Role[];
};

const items: readonly NavigationItem[] = [
  { to: "/", label: "nav.home", icon: HomeOutlined },
  { to: "/about", label: "nav.about", icon: InfoOutlined },
];

export function navigationFor(held: readonly Role[]): NavigationItem[] {
  return items.filter(
    (item) => item.roles === undefined || item.roles.some((role) => held.includes(role)),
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
