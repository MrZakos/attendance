import Box from "@mui/material/Box";
import Tab from "@mui/material/Tab";
import Tabs from "@mui/material/Tabs";
import { Link as RouterLink, useLocation } from "react-router";

export type PageTab = { to: string; label: string };

export function PageTabs({ label, pages }: { label: string; pages: readonly PageTab[] }) {
  const { pathname } = useLocation();
  const current =
    pages.find((page) => pathname === page.to || pathname.startsWith(`${page.to}/`))?.to ?? false;

  return (
    <Box component="nav" aria-label={label} sx={{ borderBottom: 1, borderColor: "divider" }}>
      <Tabs value={current} variant="scrollable" scrollButtons="auto" allowScrollButtonsMobile>
        {pages.map((page) => (
          <Tab
            key={page.to}
            component={RouterLink}
            to={page.to}
            value={page.to}
            label={page.label}
            aria-current={page.to === current ? "page" : undefined}
          />
        ))}
      </Tabs>
    </Box>
  );
}
