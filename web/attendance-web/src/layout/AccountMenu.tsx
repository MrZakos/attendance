import AccountCircle from "@mui/icons-material/AccountCircle";
import Logout from "@mui/icons-material/Logout";
import ManageAccounts from "@mui/icons-material/ManageAccountsOutlined";
import Person from "@mui/icons-material/PersonOutlined";
import IconButton from "@mui/material/IconButton";
import ListItemIcon from "@mui/material/ListItemIcon";
import Menu from "@mui/material/Menu";
import MenuItem from "@mui/material/MenuItem";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import { SignOutFailure } from "../auth/SignOutFailure";
import { useSignOut } from "../auth/useSignOut";
import type { Session } from "../auth/session";

export function AccountMenu({ session }: { session: Session }) {
  const { t } = useTranslation();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const menuId = useId();
  const { signOut, signingOut, failure, dismissFailure } = useSignOut();
  const navigate = useNavigate();
  const name = session.displayName ?? session.signInName ?? "";

  return (
    <>
      <IconButton
        color="inherit"
        aria-label={t("account.menu", { name })}
        aria-haspopup="menu"
        aria-controls={anchor === null ? undefined : menuId}
        aria-expanded={anchor === null ? undefined : "true"}
        onClick={(event) => setAnchor(event.currentTarget)}
      >
        <AccountCircle />
      </IconButton>
      <Menu id={menuId} anchorEl={anchor} open={anchor !== null} onClose={() => setAnchor(null)}>
        <MenuItem disabled>
          <ListItemIcon>
            <Person fontSize="small" />
          </ListItemIcon>
          {name}
        </MenuItem>
        <MenuItem
          onClick={() => {
            setAnchor(null);
            void navigate("/account");
          }}
        >
          <ListItemIcon>
            <ManageAccounts fontSize="small" />
          </ListItemIcon>
          {t("account.open")}
        </MenuItem>
        <MenuItem
          disabled={signingOut}
          onClick={() => {
            setAnchor(null);
            signOut();
          }}
        >
          <ListItemIcon>
            <Logout fontSize="small" />
          </ListItemIcon>
          {t("account.signOut")}
        </MenuItem>
      </Menu>
      <SignOutFailure failure={failure} onClose={dismissFailure} />
    </>
  );
}
