import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import { useEffect, useRef } from "react";
import { useTranslation } from "react-i18next";

export function Notice({
  message,
  severity = "success",
  onClose,
}: {
  message: string | undefined;
  severity?: "success" | "warning";
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const output = useRef<HTMLOutputElement>(null);

  useEffect(() => {
    if (message !== undefined) {
      output.current?.focus();
    }
  }, [message]);

  return (
    <Box component="output" ref={output} tabIndex={-1} aria-live="off">
      {message !== undefined && (
        <Alert
          severity={severity}
          role="none"
          onClose={() => {
            onClose();
            output.current?.focus();
          }}
          closeText={t("close")}
        >
          {message}
        </Alert>
      )}
    </Box>
  );
}
