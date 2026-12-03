import Button from "@mui/material/Button";
import Dialog from "@mui/material/Dialog";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import Typography from "@mui/material/Typography";
import {
  createContext,
  useCallback,
  useContext,
  useId,
  useRef,
  useState,
  type ReactNode,
} from "react";
import { useTranslation } from "react-i18next";
import { leavePage } from "../app/leavePage";
import { useServices } from "../app/services";
import { sessionQuery, useSession, type Session } from "./session";
import { SignInSteps } from "./SignInSteps";
import type { Reauthenticate } from "./withReauthentication";

type Request = {
  id: number;
  confirmed: Promise<boolean>;
  settle: (confirmed: boolean) => void;
};

const ReauthenticationContext = createContext<Reauthenticate | undefined>(undefined);

export function ReauthenticationProvider({ children }: { children: ReactNode }) {
  const open = useRef<Request | undefined>(undefined);
  const lastId = useRef(0);
  const [request, setRequest] = useState<Request>();

  const reauthenticate = useCallback(() => {
    if (open.current !== undefined) {
      return open.current.confirmed;
    }

    let settle: (confirmed: boolean) => void = () => undefined;
    const confirmed = new Promise<boolean>((resolve) => {
      settle = resolve;
    });
    lastId.current += 1;
    const created: Request = { id: lastId.current, confirmed, settle };
    open.current = created;
    setRequest(created);
    return confirmed;
  }, []);

  const finish = (id: number, confirmed: boolean) => {
    const current = open.current;
    if (current?.id !== id) {
      return;
    }

    open.current = undefined;
    setRequest(undefined);
    current.settle(confirmed);
  };

  return (
    <ReauthenticationContext value={reauthenticate}>
      {children}
      {request !== undefined && (
        <ReauthenticationDialog
          key={request.id}
          onFinish={(confirmed) => finish(request.id, confirmed)}
        />
      )}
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

function ReauthenticationDialog({ onFinish }: { onFinish: (confirmed: boolean) => void }) {
  const { t } = useTranslation("auth");
  const { api, queryClient } = useServices();
  const { data } = useSession();
  const [person] = useState(data?.userId);
  const [passkeyOnly] = useState(data?.mfaEnrolled === true && !data.authenticatorEnabled);
  const titleId = useId();

  const confirm = async () => {
    let now: Session | undefined;
    try {
      now = await queryClient.fetchQuery({ ...sessionQuery(api), staleTime: 0, retry: false });
    } catch {
      now = undefined;
    }

    if (now?.userId !== person) {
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
          passkeyOnly={passkeyOnly}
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
