import DeleteOutline from "@mui/icons-material/DeleteOutlined";
import Alert from "@mui/material/Alert";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardActions from "@mui/material/CardActions";
import CardContent from "@mui/material/CardContent";
import Container from "@mui/material/Container";
import Dialog from "@mui/material/Dialog";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import IconButton from "@mui/material/IconButton";
import List from "@mui/material/List";
import ListItem from "@mui/material/ListItem";
import ListItemText from "@mui/material/ListItemText";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import { useQuery } from "@tanstack/react-query";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link as RouterLink } from "react-router";
import { FailureError, failureFromError, failureOf, type Failure } from "../api/problems";
import type { components } from "../api/schema";
import { useServices } from "../app/services";
import { formatDate } from "../format/dateTime";
import { ProblemAlert } from "./ProblemAlert";
import { useReauthenticate, withReauthentication } from "./reauthentication";
import { RecoveryCodes } from "./RecoveryCodes";
import { displayTimeZone, useRefreshIdentity, useSession } from "./session";
import { SignOutFailure } from "./SignOutFailure";
import { useSignOut } from "./useSignOut";
import { createPasskey, PasskeyCancelled, PasskeyUnavailable, passkeysSupported } from "./webauthn";

type Passkey = components["schemas"]["PasskeyView"];

type PasskeyMessage = "passkeyCancelled" | "passkeyUnsupported";

export const passkeysQueryKey = ["passkeys"] as const;

export function AccountPage() {
  const { t, i18n } = useTranslation("auth");
  const { api, queryClient } = useServices();
  const reauthenticate = useReauthenticate();
  const refreshIdentity = useRefreshIdentity();
  const { data: session } = useSession();
  const signOut = useSignOut();
  const [failure, setFailure] = useState<Failure>();
  const [message, setMessage] = useState<PasskeyMessage>();
  const [codes, setCodes] = useState<readonly string[]>();
  const [removing, setRemoving] = useState<Passkey>();
  const [busy, setBusy] = useState(false);
  const codesTitle = useId();
  const removeTitle = useId();
  const passkeys = useQuery({
    queryKey: passkeysQueryKey,
    queryFn: async () => {
      const { data, error, response } = await api.GET("/auth/passkeys");
      if (data === undefined) {
        throw new FailureError(failureOf(response, error));
      }

      return data;
    },
  });

  if (session?.signedIn !== true) {
    return null;
  }

  const zone = displayTimeZone(session);
  const nameOf = (passkey: Passkey) => passkey.name ?? t("account.unnamedPasskey");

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

  const refresh = async () => {
    await queryClient.invalidateQueries({ queryKey: passkeysQueryKey });
    await refreshIdentity();
  };

  const newRecoveryCodes = () =>
    run(async () => {
      const { data, error, response } = await withReauthentication(reauthenticate, () =>
        api.POST("/auth/mfa/recovery-codes"),
      );
      if (data === undefined) {
        setFailure(failureOf(response, error));
        return;
      }

      setCodes(data.recoveryCodes);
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
        body: {
          credential,
          name: t("account.passkeyName", { number: (passkeys.data?.length ?? 0) + 1 }),
        },
      });
      if (!response.ok) {
        setFailure(failureOf(response, error));
        return;
      }

      await refresh();
    });

  const remove = (passkey: Passkey) =>
    run(async () => {
      setRemoving(undefined);
      const { error, response } = await withReauthentication(reauthenticate, () =>
        api.DELETE("/auth/passkeys/{id}", { params: { path: { id: passkey.id } } }),
      );
      if (!response.ok) {
        setFailure(failureOf(response, error));
        return;
      }

      await refresh();
    });

  return (
    <Container maxWidth="md" sx={{ py: 3 }}>
      <Stack spacing={2.5}>
        <Stack spacing={0.5}>
          <Typography variant="h4" component="h1">
            {t("account.title")}
          </Typography>
          <Typography color="text.secondary">
            {session.displayName} · {session.signInName}
          </Typography>
        </Stack>
        {failure !== undefined && <ProblemAlert failure={failure} />}
        {message !== undefined && <Alert severity="error">{t(`steps.${message}`)}</Alert>}
        <Card variant="outlined">
          <CardContent>
            <Typography variant="h6" component="h2" gutterBottom>
              {t("account.secondStep")}
            </Typography>
            <Typography>
              {session.authenticatorEnabled
                ? t("account.authenticatorOn")
                : t("account.authenticatorOff")}
            </Typography>
            {session.authenticatorEnabled && (
              <Typography color="text.secondary">
                {t("account.recoveryLeft", { count: session.recoveryCodesLeft })}
              </Typography>
            )}
          </CardContent>
          <CardActions>
            {session.authenticatorEnabled ? (
              <Button disabled={busy} onClick={() => void newRecoveryCodes()}>
                {t("account.newRecoveryCodes")}
              </Button>
            ) : (
              <Button component={RouterLink} to="/enrol?method=authenticator">
                {t("account.setUpAuthenticator")}
              </Button>
            )}
          </CardActions>
        </Card>
        <Card variant="outlined">
          <CardContent>
            <Typography variant="h6" component="h2" gutterBottom>
              {t("account.passkeys")}
            </Typography>
            {passkeys.data?.length === 0 && (
              <Typography color="text.secondary">{t("account.noPasskeys")}</Typography>
            )}
            {passkeys.error !== null && <ProblemAlert failure={failureFromError(passkeys.error)} />}
            <List disablePadding>
              {(passkeys.data ?? []).map((passkey) => (
                <ListItem
                  key={passkey.id}
                  disableGutters
                  secondaryAction={
                    <IconButton
                      edge="end"
                      aria-label={t("account.removePasskey", { name: nameOf(passkey) })}
                      disabled={busy}
                      onClick={() => setRemoving(passkey)}
                    >
                      <DeleteOutline />
                    </IconButton>
                  }
                >
                  <ListItemText
                    primary={nameOf(passkey)}
                    secondary={t("account.passkeyAdded", {
                      date: formatDate(passkey.createdAt, zone, i18n.language),
                    })}
                  />
                </ListItem>
              ))}
            </List>
          </CardContent>
          {passkeysSupported() && (
            <CardActions>
              <Button disabled={busy} onClick={() => void addPasskey()}>
                {t("account.addPasskey")}
              </Button>
            </CardActions>
          )}
        </Card>
        <Button
          variant="outlined"
          sx={{ alignSelf: "flex-start" }}
          disabled={signOut.signingOut}
          onClick={signOut.signOut}
        >
          {t("account.signOut", { ns: "common" })}
        </Button>
      </Stack>
      <Dialog
        open={codes !== undefined}
        aria-labelledby={codesTitle}
        fullWidth
        maxWidth="sm"
        onClose={() => undefined}
      >
        <DialogContent>
          <RecoveryCodes
            codes={codes ?? []}
            titleId={codesTitle}
            onDone={() => {
              setCodes(undefined);
              void refreshIdentity();
            }}
          />
        </DialogContent>
      </Dialog>
      <Dialog
        open={removing !== undefined}
        aria-labelledby={removeTitle}
        onClose={() => setRemoving(undefined)}
      >
        <DialogTitle id={removeTitle}>
          {t("account.confirmRemove", { name: removing === undefined ? "" : nameOf(removing) })}
        </DialogTitle>
        <DialogContent>
          <Typography>{t("account.confirmRemoveBody")}</Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setRemoving(undefined)}>{t("account.cancel")}</Button>
          <Button
            color="error"
            variant="contained"
            onClick={() => {
              if (removing !== undefined) {
                void remove(removing);
              }
            }}
          >
            {t("account.remove")}
          </Button>
        </DialogActions>
      </Dialog>
      <SignOutFailure failure={signOut.failure} onClose={signOut.dismissFailure} />
    </Container>
  );
}
