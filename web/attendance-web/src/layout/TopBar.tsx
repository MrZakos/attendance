import AppBar from "@mui/material/AppBar";
import Box from "@mui/material/Box";
import Link from "@mui/material/Link";
import Toolbar from "@mui/material/Toolbar";
import Typography from "@mui/material/Typography";
import { useTranslation } from "react-i18next";
import { Link as RouterLink } from "react-router";
import type { Session } from "../auth/session";
import { AccountMenu } from "./AccountMenu";
import { LanguageSwitch } from "./LanguageSwitch";

export function TopBar({ session }: { session: Session | undefined }) {
  const { t } = useTranslation();
  const company = session?.companyName ?? undefined;
  return (
    <AppBar position="fixed" sx={{ zIndex: (theme) => theme.zIndex.drawer + 1 }}>
      <Toolbar sx={{ gap: 1 }}>
        <Box sx={{ flexGrow: 1, minWidth: 0 }}>
          <Link
            component={RouterLink}
            to="/"
            color="inherit"
            underline="none"
            variant="h6"
            noWrap
            sx={{ display: "block" }}
          >
            {t("appName")}
          </Link>
          {company !== undefined && (
            <Typography variant="body2" component="p" noWrap>
              {company}
            </Typography>
          )}
        </Box>
        <LanguageSwitch />
        {session !== undefined && <AccountMenu session={session} />}
      </Toolbar>
    </AppBar>
  );
}
