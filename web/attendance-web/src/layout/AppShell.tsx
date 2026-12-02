import Box from "@mui/material/Box";
import type { Theme } from "@mui/material/styles";
import Toolbar from "@mui/material/Toolbar";
import useMediaQuery from "@mui/material/useMediaQuery";
import { Outlet } from "react-router";
import { knownRoles, useSession } from "../auth/session";
import { BottomBar, bottomBarSpace } from "./BottomBar";
import { navigationFor } from "./navigation";
import { SideNavigation } from "./SideNavigation";
import { TopBar } from "./TopBar";

export function AppShell() {
  const { data } = useSession();
  const session = data?.signedIn === true ? data : undefined;
  const items = session === undefined ? [] : navigationFor(knownRoles(session));
  const wide = useMediaQuery((theme: Theme) => theme.breakpoints.up("sm"), { noSsr: true });
  const bottomBar = items.length > 0 && !wide;

  return (
    <Box sx={{ display: "flex", minHeight: "100dvh" }}>
      <TopBar session={session} />
      {items.length > 0 && wide && <SideNavigation items={items} />}
      <Box component="main" sx={{ flexGrow: 1, minWidth: 0, pb: bottomBar ? bottomBarSpace : 0 }}>
        <Toolbar />
        <Outlet />
      </Box>
      {bottomBar && <BottomBar items={items} />}
    </Box>
  );
}
