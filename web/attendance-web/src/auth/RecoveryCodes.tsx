import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Checkbox from "@mui/material/Checkbox";
import FormControlLabel from "@mui/material/FormControlLabel";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useCopy } from "../app/useCopy";
import { StepHeading } from "../layout/StepHeading";

export function RecoveryCodes({
  codes,
  titleId,
  focus = false,
  onDone,
}: {
  codes: readonly string[];
  titleId?: string;
  focus?: boolean;
  onDone: () => void;
}) {
  const { t } = useTranslation("auth");
  const [stored, setStored] = useState(false);
  const { copied, copy } = useCopy();

  return (
    <Stack spacing={2.5}>
      <Stack spacing={1.5} data-print>
        <StepHeading id={titleId} variant="h5" focus={focus}>
          {t("recovery.title")}
        </StepHeading>
        <Typography>{t("recovery.intro")}</Typography>
        <Box
          component="ol"
          aria-label={t("recovery.codesLabel")}
          sx={{
            m: 0,
            pl: 4,
            columnCount: { xs: 1, sm: 2 },
            fontFamily: "ui-monospace, SFMono-Regular, Consolas, monospace",
            fontSize: 18,
            lineHeight: 2,
          }}
        >
          {codes.map((code) => (
            <li key={code}>{code}</li>
          ))}
        </Box>
      </Stack>
      <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: "wrap" }}>
        <Button variant="outlined" onClick={() => void copy(codes.join("\n"))}>
          {copied ? t("recovery.copied") : t("recovery.copy")}
        </Button>
        <Button variant="outlined" onClick={() => window.print()}>
          {t("recovery.print")}
        </Button>
      </Stack>
      <FormControlLabel
        control={
          <Checkbox checked={stored} onChange={(event) => setStored(event.target.checked)} />
        }
        label={t("recovery.stored")}
      />
      <Button variant="contained" size="large" disabled={!stored} onClick={onDone}>
        {t("recovery.continue")}
      </Button>
    </Stack>
  );
}
