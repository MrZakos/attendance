import Alert from "@mui/material/Alert";
import { useTranslation } from "react-i18next";
import type { Failure } from "../api/problems";

export function ProblemAlert({ failure }: { failure: Failure }) {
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

  return <Alert severity="error">{wait === undefined ? message : `${message} ${wait}`}</Alert>;
}
