import Button from "@mui/material/Button";
import Divider from "@mui/material/Divider";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import { useTranslation } from "react-i18next";
import type { DemoAccount } from "./demoAccounts";

export function DemoSignIn({
  accounts,
  disabled,
  onPick,
}: {
  accounts: readonly DemoAccount[];
  disabled: boolean;
  onPick: (account: DemoAccount) => void;
}) {
  const { t } = useTranslation("auth");

  return (
    <Stack spacing={1.5}>
      <Divider />
      <Typography variant="subtitle1" component="h2">
        {t("demo.title")}
      </Typography>
      <Typography variant="body2" color="text.secondary">
        {t("demo.intro")}
      </Typography>
      <Stack spacing={1}>
        {accounts.map((account) => {
          const role = t(`roles.${account.role}`, { ns: "common" });
          return (
            <Button
              key={account.signInName}
              variant="outlined"
              disabled={disabled}
              aria-label={t("demo.signInAs", { role })}
              onClick={() => onPick(account)}
              fullWidth
            >
              {role}
            </Button>
          );
        })}
      </Stack>
    </Stack>
  );
}
