import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import type { Ref } from "react";
import { useTranslation } from "react-i18next";
import type { Failure } from "../api/problems";

export function ProblemAlert({
  failure,
  detail,
  onClose,
  ref,
}: {
  failure: Failure;
  detail?: string;
  onClose?: () => void;
  ref?: Ref<HTMLDivElement>;
}) {
  const { t } = useTranslation("problems");
  const message =
    failure.kind === "network"
      ? t("network")
      : failure.code === undefined
        ? t("unknown")
        : t(`codes.${failure.code}`);
  const wait =
    failure.kind === "problem" && failure.retryAfterSeconds !== undefined
      ? t("retryAfter", { count: failure.retryAfterSeconds })
      : undefined;

  return (
    <Alert ref={ref} severity="error" onClose={onClose} closeText={t("close", { ns: "common" })}>
      {wait === undefined ? message : `${message} ${wait}`}
      {detail !== undefined && (
        <Box component="span" sx={{ display: "block", mt: 0.5 }}>
          {detail}
        </Box>
      )}
    </Alert>
  );
}
