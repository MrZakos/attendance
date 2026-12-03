import Box from "@mui/material/Box";
import Tab from "@mui/material/Tab";
import Tabs from "@mui/material/Tabs";
import { useTranslation } from "react-i18next";
import { Link as RouterLink, useLocation } from "react-router";

const pages = [
  { to: "/team/presence", label: "tabs.presence" },
  { to: "/team/shifts", label: "tabs.shifts" },
] as const;

export function TeamTabs() {
  const { t } = useTranslation("team");
  const { pathname } = useLocation();
  const current = pages.find((page) => page.to === pathname)?.to ?? false;

  return (
    <Box
      component="nav"
      aria-label={t("tabs.label")}
      sx={{ borderBottom: 1, borderColor: "divider" }}
    >
      <Tabs value={current}>
        {pages.map((page) => (
          <Tab
            key={page.to}
            component={RouterLink}
            to={page.to}
            value={page.to}
            label={t(page.label)}
            aria-current={page.to === current ? "page" : undefined}
          />
        ))}
      </Tabs>
    </Box>
  );
}
