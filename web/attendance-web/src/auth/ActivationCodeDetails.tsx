import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import { useTranslation } from "react-i18next";
import { useCopy } from "../app/useCopy";

export function ActivationCodeDetails({
  titleId,
  title,
  intro,
  signInName,
  activationCode,
  onDone,
}: {
  titleId: string;
  title: string;
  intro: string;
  signInName: string;
  activationCode: string;
  onDone: () => void;
}) {
  const { t } = useTranslation();
  const { copied, copy } = useCopy();

  return (
    <>
      <DialogTitle id={titleId}>{title}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} data-print>
          <Typography>{intro}</Typography>
          <Box component="dl" sx={{ m: 0, display: "grid", gap: 1 }}>
            <Typography component="dt" color="text.secondary">
              {t("code.signInName")}
            </Typography>
            <Typography component="dd" sx={{ m: 0, fontSize: 20, overflowWrap: "anywhere" }}>
              {signInName}
            </Typography>
            <Typography component="dt" color="text.secondary">
              {t("code.activationCode")}
            </Typography>
            <Typography
              component="dd"
              sx={{
                m: 0,
                fontFamily: "ui-monospace, SFMono-Regular, Consolas, monospace",
                fontSize: 22,
                overflowWrap: "anywhere",
              }}
            >
              {activationCode}
            </Typography>
          </Box>
        </Stack>
      </DialogContent>
      <DialogActions sx={{ flexWrap: "wrap", gap: 1 }}>
        <Button onClick={() => void copy(`${signInName}\n${activationCode}`)}>
          {copied ? t("code.copied") : t("code.copy")}
        </Button>
        <Button onClick={() => window.print()}>{t("code.print")}</Button>
        <Button variant="contained" onClick={onDone}>
          {t("code.done")}
        </Button>
      </DialogActions>
    </>
  );
}
