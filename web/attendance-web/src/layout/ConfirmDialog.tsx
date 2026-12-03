import Alert from "@mui/material/Alert";
import Button from "@mui/material/Button";
import Dialog from "@mui/material/Dialog";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import Stack from "@mui/material/Stack";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { failureFromError, type Failure } from "../api/problems";
import { ProblemAlert } from "../auth/ProblemAlert";

export function ConfirmDialog({
  title,
  body,
  confirm,
  busyLabel,
  danger,
  onConfirm,
  onClose,
}: {
  title: string;
  body: string;
  confirm: string;
  busyLabel?: string;
  danger: boolean;
  onConfirm: () => Promise<Failure | undefined>;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const titleId = useId();
  const [failure, setFailure] = useState<Failure>();
  const [busy, setBusy] = useState(false);

  const run = async () => {
    if (busy) {
      return;
    }

    setBusy(true);
    setFailure(undefined);
    try {
      setFailure(await onConfirm());
    } catch (error) {
      setFailure(failureFromError(error));
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog open onClose={busy ? undefined : onClose} aria-labelledby={titleId}>
      <DialogTitle id={titleId}>{title}</DialogTitle>
      <DialogContent>
        <Stack spacing={2}>
          {failure !== undefined && <ProblemAlert failure={failure} />}
          <Alert severity={danger ? "warning" : "info"}>{body}</Alert>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={busy}>
          {t("cancel")}
        </Button>
        <Button
          variant="contained"
          color={danger ? "error" : "primary"}
          aria-disabled={busy}
          sx={busy ? { opacity: 0.65 } : undefined}
          onClick={() => void run()}
        >
          {busy && busyLabel !== undefined ? busyLabel : confirm}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
