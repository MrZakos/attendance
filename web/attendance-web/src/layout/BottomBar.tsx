import BottomNavigation from "@mui/material/BottomNavigation";
import BottomNavigationAction from "@mui/material/BottomNavigationAction";
import Paper from "@mui/material/Paper";
import { useTranslation } from "react-i18next";
import { Link, useLocation } from "react-router";
import { activeItem, type NavigationItem } from "./navigation";

export const bottomBarSpace = "calc(56px + env(safe-area-inset-bottom, 0px))";

export function BottomBar({ items }: { items: readonly NavigationItem[] }) {
  const { t } = useTranslation();
  const { pathname } = useLocation();
  const active = activeItem(pathname, items);

  return (
    <Paper
      component="nav"
      aria-label={t("nav.label")}
      elevation={3}
      sx={{
        position: "fixed",
        left: 0,
        right: 0,
        bottom: 0,
        pb: "env(safe-area-inset-bottom, 0px)",
      }}
    >
      <BottomNavigation showLabels value={active?.to ?? null}>
        {items.map((item) => {
          const Icon = item.icon;
          return (
            <BottomNavigationAction
              key={item.to}
              component={Link}
              to={item.to}
              value={item.to}
              label={t(item.label)}
              icon={<Icon />}
              aria-current={item === active ? "page" : undefined}
            />
          );
        })}
      </BottomNavigation>
    </Paper>
  );
}
