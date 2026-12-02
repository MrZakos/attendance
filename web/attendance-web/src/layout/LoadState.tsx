import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import CircularProgress from "@mui/material/CircularProgress";
import { useTranslation } from "react-i18next";
import type { Failure } from "../api/problems";
import { ProblemAlert } from "../auth/ProblemAlert";

export function Loading() {
  const { t } = useTranslation();
  return (
    <Box sx={{ display: "flex", justifyContent: "center", py: 6 }}>
      <CircularProgress aria-label={t("loading")} />
    </Box>
  );
}

export function LoadFailure({ failure, onRetry }: { failure: Failure; onRetry: () => void }) {
  const { t } = useTranslation();
  return (
    <Box
      sx={{
        maxWidth: 560,
        mx: "auto",
        px: 2,
        py: 4,
        display: "grid",
        gap: 2,
        justifyItems: "start",
      }}
    >
      <ProblemAlert failure={failure} />
      <Button variant="outlined" onClick={onRetry}>
        {t("retry")}
      </Button>
    </Box>
  );
}
