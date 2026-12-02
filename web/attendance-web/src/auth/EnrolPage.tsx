import { zodResolver } from "@hookform/resolvers/zod";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardActions from "@mui/material/CardActions";
import CardContent from "@mui/material/CardContent";
import Container from "@mui/material/Container";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { useTranslation } from "react-i18next";
import { useNavigate, useSearchParams } from "react-router";
import { failureFromError, failureOf, type Failure } from "../api/problems";
import { useServices } from "../app/services";
import { z } from "../app/validation";
import { ProblemAlert } from "./ProblemAlert";
import { QrCode } from "./QrCode";
import { useReauthenticate, withReauthentication } from "./reauthentication";
import { RecoveryCodes } from "./RecoveryCodes";
import { useRefreshIdentity } from "./session";
import { createPasskey, PasskeyCancelled, PasskeyUnavailable, passkeysSupported } from "./webauthn";

type Phase =
  | { kind: "choose" }
  | { kind: "authenticator"; sharedKey: string; uri: string }
  | { kind: "codes"; codes: readonly string[] };

type PasskeyMessage = "passkeyCancelled" | "passkeyUnsupported";

const enableForm = z.object({ code: z.string().regex(/^\s*\d{3}\s?\d{3}\s*$/) });

type EnableForm = z.infer<typeof enableForm>;

export function EnrolPage() {
  const { t } = useTranslation("auth");
  const { api } = useServices();
  const reauthenticate = useReauthenticate();
  const refreshIdentity = useRefreshIdentity();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const addingAuthenticator = searchParams.get("method") === "authenticator";
  const [phase, setPhase] = useState<Phase>({ kind: "choose" });
  const [failure, setFailure] = useState<Failure>();
  const [message, setMessage] = useState<PasskeyMessage>();
  const [busy, setBusy] = useState(false);

  const leave = async () => {
    await refreshIdentity();
    await navigate(addingAuthenticator ? "/account" : "/", { replace: true });
  };

  const run = async (work: () => Promise<void>) => {
    setBusy(true);
    setFailure(undefined);
    setMessage(undefined);
    try {
      await work();
    } catch (error) {
      if (error instanceof PasskeyCancelled) {
        setMessage("passkeyCancelled");
      } else if (error instanceof PasskeyUnavailable) {
        setMessage("passkeyUnsupported");
      } else {
        setFailure(failureFromError(error));
      }
    } finally {
      setBusy(false);
    }
  };

  const startAuthenticator = () =>
    run(async () => {
      const { data, error, response } = await withReauthentication(reauthenticate, () =>
        api.POST("/auth/mfa/authenticator"),
      );
      if (data === undefined) {
        setFailure(failureOf(response, error));
        return;
      }

      setPhase({ kind: "authenticator", sharedKey: data.sharedKey, uri: data.authenticatorUri });
    });

  const enable = (code: string) =>
    run(async () => {
      const { data, error, response } = await api.POST("/auth/mfa/authenticator/enable", {
        body: { code: code.replaceAll(/\s/g, "") },
      });
      if (data === undefined) {
        setFailure(failureOf(response, error));
        return;
      }

      setPhase({ kind: "codes", codes: data.recoveryCodes });
    });

  const addPasskey = () =>
    run(async () => {
      const options = await withReauthentication(reauthenticate, () =>
        api.POST("/auth/passkeys/creation-options"),
      );
      if (options.data === undefined) {
        setFailure(failureOf(options.response, options.error));
        return;
      }

      const credential = await createPasskey(options.data);
      const { error, response } = await api.POST("/auth/passkeys", {
        body: { credential, name: t("account.passkeyName", { number: 1 }) },
      });
      if (!response.ok) {
        setFailure(failureOf(response, error));
        return;
      }

      await leave();
    });

  return (
    <Container maxWidth="md" sx={{ py: 3 }}>
      <Stack spacing={2.5}>
        <Typography variant="h4" component="h1">
          {t("enrol.title")}
        </Typography>
        {failure !== undefined && <ProblemAlert failure={failure} />}
        {message !== undefined && <Alert severity="error">{t(`steps.${message}`)}</Alert>}
        {phase.kind === "choose" && (
          <>
            <Typography>{addingAuthenticator ? t("enrol.addIntro") : t("enrol.intro")}</Typography>
            <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
              <Card variant="outlined" sx={{ flex: 1, display: "flex", flexDirection: "column" }}>
                <CardContent sx={{ flexGrow: 1 }}>
                  <Typography variant="h6" component="h2" gutterBottom>
                    {t("enrol.authenticator")}
                  </Typography>
                  <Typography variant="body2" color="text.secondary">
                    {t("enrol.authenticatorHint")}
                  </Typography>
                </CardContent>
                <CardActions>
                  <Button
                    variant="contained"
                    disabled={busy}
                    onClick={() => void startAuthenticator()}
                  >
                    {t("enrol.start")}
                  </Button>
                </CardActions>
              </Card>
              {!addingAuthenticator && passkeysSupported() && (
                <Card variant="outlined" sx={{ flex: 1, display: "flex", flexDirection: "column" }}>
                  <CardContent sx={{ flexGrow: 1 }}>
                    <Typography variant="h6" component="h2" gutterBottom>
                      {t("enrol.passkey")}
                    </Typography>
                    <Typography variant="body2" color="text.secondary">
                      {t("enrol.passkeyHint")}
                    </Typography>
                  </CardContent>
                  <CardActions>
                    <Button variant="contained" disabled={busy} onClick={() => void addPasskey()}>
                      {busy ? t("enrol.addingPasskey") : t("enrol.addPasskey")}
                    </Button>
                  </CardActions>
                </Card>
              )}
            </Stack>
          </>
        )}
        {phase.kind === "authenticator" && (
          <AuthenticatorSetup
            sharedKey={phase.sharedKey}
            uri={phase.uri}
            busy={busy}
            onEnable={(code) => void enable(code)}
          />
        )}
        {phase.kind === "codes" && (
          <RecoveryCodes codes={phase.codes} onDone={() => void leave()} />
        )}
      </Stack>
    </Container>
  );
}

function AuthenticatorSetup({
  sharedKey,
  uri,
  busy,
  onEnable,
}: {
  sharedKey: string;
  uri: string;
  busy: boolean;
  onEnable: (code: string) => void;
}) {
  const { t } = useTranslation("auth");
  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useForm<EnableForm>({ resolver: zodResolver(enableForm), defaultValues: { code: "" } });
  const code = register("code");

  return (
    <Stack
      component="form"
      noValidate
      spacing={2.5}
      onSubmit={(event) => void handleSubmit(({ code: typed }) => onEnable(typed))(event)}
    >
      <Typography>{t("enrol.scan")}</Typography>
      <Box
        sx={{
          alignSelf: "center",
          p: 1,
          bgcolor: "#ffffff",
          border: 1,
          borderColor: "divider",
          borderRadius: 1,
          lineHeight: 0,
        }}
      >
        <QrCode value={uri} label={t("enrol.qrLabel")} />
      </Box>
      <Typography variant="body2" color="text.secondary">
        {t("enrol.keyLabel")}
      </Typography>
      <Typography
        component="code"
        sx={{
          fontFamily: "ui-monospace, SFMono-Regular, Consolas, monospace",
          fontSize: 18,
          overflowWrap: "anywhere",
        }}
      >
        {sharedKey.toUpperCase()}
      </Typography>
      <TextField
        {...code}
        inputRef={code.ref}
        label={t("enrol.confirmCode")}
        autoComplete="one-time-code"
        required
        error={errors.code !== undefined}
        helperText={errors.code === undefined ? undefined : t("steps.codeRequired")}
        slotProps={{ htmlInput: { inputMode: "numeric" } }}
      />
      <Button type="submit" variant="contained" size="large" disabled={busy}>
        {busy ? t("enrol.enabling") : t("enrol.enable")}
      </Button>
    </Stack>
  );
}
