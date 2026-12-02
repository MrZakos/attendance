import Button from "@mui/material/Button";
import Dialog from "@mui/material/Dialog";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import Typography from "@mui/material/Typography";
import { createContext, useCallback, useContext, useId, useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { readProblem } from "../api/problems";
import { leavePage } from "../app/leavePage";
import { sessionQueryKey, useServices } from "../app/services";
import { useSession, type Session } from "./session";
import { SignInSteps } from "./SignInSteps";

export type Reauthenticate = () => Promise<boolean>;

export const reauthenticationRequired = "reauthentication-required";

const ReauthenticationContext = createContext<Reauthenticate | undefined>(undefined);

export function ReauthenticationProvider({ children }: { children: ReactNode }) {
  const [pending, setPending] = useState<((confirmed: boolean) => void) | undefined>();

  const reauthenticate = useCallback(
    () => new Promise<boolean>((resolve) => setPending(() => resolve)),
    [],
  );

  const finish = (confirmed: boolean) => {
    pending?.(confirmed);
    setPending(undefined);
  };

  return (
    <ReauthenticationContext value={reauthenticate}>
      {children}
      {pending !== undefined && <ReauthenticationDialog onFinish={finish} />}
    </ReauthenticationContext>
  );
}

export function useReauthenticate(): Reauthenticate {
  const reauthenticate = useContext(ReauthenticationContext);
  if (reauthenticate === undefined) {
    throw new Error("useReauthenticate needs a ReauthenticationProvider above it.");
  }

  return reauthenticate;
}

export async function withReauthentication<T extends { error?: unknown; response: Response }>(
  reauthenticate: Reauthenticate,
  call: () => Promise<T>,
): Promise<T> {
  const first = await call();
  if (
    first.response.status !== 403 ||
    readProblem(first.error)?.code !== reauthenticationRequired
  ) {
    return first;
  }

  return (await reauthenticate()) ? call() : first;
}

function ReauthenticationDialog({ onFinish }: { onFinish: (confirmed: boolean) => void }) {
  const { t } = useTranslation("auth");
  const { queryClient } = useServices();
  const { data } = useSession();
  const [person] = useState(data?.userId);
  const titleId = useId();

  const confirm = () => {
    if (queryClient.getQueryData<Session>(sessionQueryKey)?.userId !== person) {
      leavePage("/");
      return;
    }

    onFinish(true);
  };

  return (
    <Dialog open onClose={() => onFinish(false)} aria-labelledby={titleId} fullWidth maxWidth="xs">
      <DialogTitle id={titleId}>{t("reauth.title")}</DialogTitle>
      <DialogContent>
        <Typography sx={{ mb: 2 }}>{t("reauth.intro")}</Typography>
        <SignInSteps
          fixedName={data?.signInName ?? undefined}
          keepData
          onSignedIn={confirm}
          onEnrolmentNeeded={confirm}
        />
      </DialogContent>
      <DialogActions>
        <Button onClick={() => onFinish(false)}>{t("reauth.cancel")}</Button>
      </DialogActions>
    </Dialog>
  );
}
