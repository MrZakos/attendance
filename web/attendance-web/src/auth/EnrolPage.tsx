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
import { Navigate, useNavigate, useSearchParams } from "react-router";
import { failureOf } from "../api/problems";
import { useServices } from "../app/services";
import { z } from "../app/validation";
import { StepHeading } from "../layout/StepHeading";
import { authenticatorCode } from "./codes";
import { addPasskey } from "./passkeys";
import { ProblemAlert } from "./ProblemAlert";
import { QrCode } from "./QrCode";
import { useReauthenticate } from "./reauthentication";
import { RecoveryCodes } from "./RecoveryCodes";
import { needsSecondStep, useRefreshIdentity, useSession } from "./session";
import { useAction } from "./useAction";
import { passkeysSupported } from "./webauthn";
import { withReauthentication } from "./withReauthentication";

type Phase =
  | { kind: "choose" }
  | { kind: "authenticator"; sharedKey: string; uri: string }
  | { kind: "codes"; codes: readonly string[] };

const enableForm = z.object({
  code: z.string().refine((code) => authenticatorCode(code) !== undefined),
});

type EnableForm = z.infer<typeof enableForm>;

export function EnrolPage() {
  const { t } = useTranslation("auth");
  const { api } = useServices();
  const reauthenticate = useReauthenticate();
  const refreshIdentity = useRefreshIdentity();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const { data: session } = useSession();
  const addingAuthenticator = searchParams.get("method") === "authenticator";
  const [phase, setPhase] = useState<Phase>({ kind: "choose" });
  const action = useAction();

  if (phase.kind === "choose" && session !== undefined) {
    if (addingAuthenticator && session.authenticatorEnabled) {
      return <Navigate to="/account" replace />;
    }

    if (!addingAuthenticator && !needsSecondStep(session)) {
      return <Navigate to="/" replace />;
    }
  }

  const leave = async () => {
    await refreshIdentity();
    await navigate(addingAuthenticator ? "/account" : "/", { replace: true });
  };

  const startAuthenticator = () =>
    action.run(async () => {
      const { data, error, response } = await withReauthentication(reauthenticate, () =>
        api.POST("/auth/mfa/authenticator"),
      );
      if (data === undefined) {
        action.fail(failureOf(response, error));
        return;
      }

      setPhase({ kind: "authenticator", sharedKey: data.sharedKey, uri: data.authenticatorUri });
    });

  const enable = (code: string) =>
    action.run(async () => {
      const { data, error, response } = await withReauthentication(reauthenticate, () =>
        api.POST("/auth/mfa/authenticator/enable", { body: { code } }),
      );
      if (data === undefined) {
        action.fail(failureOf(response, error));
        return;
      }

      setPhase({ kind: "codes", codes: data.recoveryCodes });
    });

  const createPasskey = () =>
    action.run(async () => {
      const { error, response } = await addPasskey(
        api,
        reauthenticate,
        t("account.passkeyName", { number: 1 }),
      );
      if (!response.ok) {
        action.fail(failureOf(response, error));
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
        {action.failure !== undefined && <ProblemAlert failure={action.failure} />}
        {action.message !== undefined && (
          <Alert severity="error">{t(`steps.${action.message}`)}</Alert>
        )}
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
                    disabled={action.busy}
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
                    <Button
                      variant="contained"
                      disabled={action.busy}
                      onClick={() => void createPasskey()}
                    >
                      {action.busy ? t("enrol.addingPasskey") : t("enrol.addPasskey")}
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
            busy={action.busy}
            onEnable={(code) => void enable(code)}
          />
        )}
        {phase.kind === "codes" && (
          <RecoveryCodes codes={phase.codes} focus onDone={() => void leave()} />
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
      onSubmit={(event) =>
        void handleSubmit(({ code: typed }) => onEnable(authenticatorCode(typed) ?? typed))(event)
      }
    >
      <StepHeading focus>{t("enrol.authenticator")}</StepHeading>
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
