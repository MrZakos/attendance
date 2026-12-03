import { zodResolver } from "@hookform/resolvers/zod";
import Alert from "@mui/material/Alert";
import Autocomplete from "@mui/material/Autocomplete";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Dialog from "@mui/material/Dialog";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import { useId, useMemo, useState } from "react";
import {
  Controller,
  useForm,
  type FieldValues,
  type Path,
  type UseFormSetError,
} from "react-hook-form";
import { useTranslation } from "react-i18next";
import { failureFromError, failureOf, readProblem, type Failure } from "../api/problems";
import type { components } from "../api/schema";
import { useServices } from "../app/services";
import { useCopy } from "../app/useCopy";
import { z } from "../app/validation";
import { ProblemAlert } from "../auth/ProblemAlert";
import { platformTimeZone } from "../auth/session";
import { formatDateTime, shownTimeZone } from "../format/dateTime";

export type Company = components["schemas"]["CompanyListItemResponse"];

type Invitation = components["schemas"]["CompanyAdminResponse"];

const companyCode = /^[a-z0-9][a-z0-9-]{1,29}$/;

const companyForm = z.object({
  name: z.string().trim().min(1).max(200),
  code: z
    .string()
    .trim()
    .regex(companyCode)
    .refine((code) => code !== "platform"),
  timeZoneId: z.string().min(1),
});

type CompanyForm = z.infer<typeof companyForm>;

const adminForm = z.object({
  localName: z.string().trim().min(1),
  displayName: z.string().trim().min(1).max(200),
});

type AdminForm = z.infer<typeof adminForm>;

function markRejectedFields<T extends FieldValues>(
  body: unknown,
  fields: readonly Path<T>[],
  setError: UseFormSetError<T>,
): boolean {
  const rejected = Object.keys(readProblem(body)?.errors ?? {});
  const known = fields.filter((field) => rejected.includes(field));
  for (const [index, field] of known.entries()) {
    setError(field, { type: "server" }, { shouldFocus: index === 0 });
  }

  return known.length > 0;
}

export function NewCompanyDialog({
  onClose,
  onCreated,
}: {
  onClose: () => void;
  onCreated: () => void;
}) {
  const { t } = useTranslation("platform");
  const { api } = useServices();
  const titleId = useId();
  const [failure, setFailure] = useState<Failure>();
  const zones = useMemo(() => Intl.supportedValuesOf("timeZone"), []);
  const {
    register,
    control,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<CompanyForm>({
    resolver: zodResolver(companyForm),
    defaultValues: { name: "", code: "", timeZoneId: platformTimeZone },
  });
  const name = register("name");
  const code = register("code");

  const submit = handleSubmit(async (values) => {
    setFailure(undefined);
    try {
      const { error, response } = await api.POST("/api/v1/platform/tenants", { body: values });
      if (response.ok) {
        onCreated();
        return;
      }

      if (!markRejectedFields(error, ["name", "code", "timeZoneId"], setError)) {
        setFailure(failureOf(response, error));
      }
    } catch (error) {
      setFailure(failureFromError(error));
    }
  });

  return (
    <Dialog open onClose={onClose} aria-labelledby={titleId} fullWidth maxWidth="sm">
      <Box component="form" noValidate onSubmit={(event) => void submit(event)}>
        <DialogTitle id={titleId}>{t("newCompany")}</DialogTitle>
        <DialogContent>
          <Stack spacing={2.5} sx={{ pt: 1 }}>
            {failure !== undefined && <ProblemAlert failure={failure} />}
            <TextField
              {...name}
              inputRef={name.ref}
              label={t("name")}
              required
              error={errors.name !== undefined}
              helperText={
                errors.name === undefined
                  ? undefined
                  : errors.name.type === "server"
                    ? t("invalidValue")
                    : t("nameRequired")
              }
            />
            <TextField
              {...code}
              inputRef={code.ref}
              label={t("code")}
              required
              autoCapitalize="none"
              spellCheck={false}
              error={errors.code !== undefined}
              helperText={errors.code === undefined ? t("codeHint") : t("codeInvalid")}
            />
            <Controller
              control={control}
              name="timeZoneId"
              render={({ field }) => (
                <Autocomplete
                  options={zones}
                  value={field.value}
                  disableClearable
                  onChange={(_, zone) => field.onChange(zone)}
                  onBlur={field.onBlur}
                  renderInput={(params) => (
                    <TextField
                      {...params}
                      inputRef={field.ref}
                      label={t("timeZone")}
                      required
                      error={errors.timeZoneId !== undefined}
                      helperText={
                        errors.timeZoneId === undefined
                          ? undefined
                          : errors.timeZoneId.type === "server"
                            ? t("invalidValue")
                            : t("zoneRequired")
                      }
                    />
                  )}
                />
              )}
            />
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose}>{t("cancel")}</Button>
          <Button type="submit" variant="contained" disabled={isSubmitting}>
            {isSubmitting ? t("creating") : t("create")}
          </Button>
        </DialogActions>
      </Box>
    </Dialog>
  );
}

export function InviteAdminDialog({ company, onClose }: { company: Company; onClose: () => void }) {
  const titleId = useId();
  const [invitation, setInvitation] = useState<Invitation>();

  return (
    <Dialog
      open
      onClose={invitation === undefined ? onClose : () => undefined}
      aria-labelledby={titleId}
      fullWidth
      maxWidth="sm"
    >
      {invitation === undefined ? (
        <InvitationForm
          company={company}
          titleId={titleId}
          onInvited={setInvitation}
          onClose={onClose}
        />
      ) : (
        <InvitationDetails
          invitation={invitation}
          zone={company.timeZoneId}
          titleId={titleId}
          onClose={onClose}
        />
      )}
    </Dialog>
  );
}

function InvitationForm({
  company,
  titleId,
  onInvited,
  onClose,
}: {
  company: Company;
  titleId: string;
  onInvited: (invitation: Invitation) => void;
  onClose: () => void;
}) {
  const { t } = useTranslation("platform");
  const { api } = useServices();
  const [failure, setFailure] = useState<Failure>();
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<AdminForm>({
    resolver: zodResolver(adminForm),
    defaultValues: { localName: "", displayName: "" },
  });
  const localName = register("localName");
  const displayName = register("displayName");

  const submit = handleSubmit(async (values) => {
    setFailure(undefined);
    try {
      const { data, error, response } = await api.POST("/api/v1/platform/tenants/{id}/admins", {
        params: { path: { id: company.id } },
        body: values,
      });
      if (data !== undefined) {
        onInvited(data);
        return;
      }

      if (!markRejectedFields(error, ["localName", "displayName"], setError)) {
        setFailure(failureOf(response, error));
      }
    } catch (error) {
      setFailure(failureFromError(error));
    }
  });

  return (
    <Box component="form" noValidate onSubmit={(event) => void submit(event)}>
      <DialogTitle id={titleId}>{t("inviteTitle", { company: company.name })}</DialogTitle>
      <DialogContent>
        <Stack spacing={2.5} sx={{ pt: 1 }}>
          {failure !== undefined && <ProblemAlert failure={failure} />}
          <TextField
            {...localName}
            inputRef={localName.ref}
            label={t("localName")}
            required
            autoCapitalize="none"
            spellCheck={false}
            error={errors.localName !== undefined}
            helperText={
              errors.localName === undefined
                ? `…@${company.code}`
                : errors.localName.type === "server"
                  ? t("invalidValue")
                  : t("localNameRequired")
            }
          />
          <TextField
            {...displayName}
            inputRef={displayName.ref}
            label={t("displayName")}
            required
            error={errors.displayName !== undefined}
            helperText={
              errors.displayName === undefined
                ? undefined
                : errors.displayName.type === "server"
                  ? t("invalidValue")
                  : t("displayNameRequired")
            }
          />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t("cancel")}</Button>
        <Button type="submit" variant="contained" disabled={isSubmitting}>
          {isSubmitting ? t("inviting") : t("invite")}
        </Button>
      </DialogActions>
    </Box>
  );
}

function InvitationDetails({
  invitation,
  zone,
  titleId,
  onClose,
}: {
  invitation: Invitation;
  zone: string;
  titleId: string;
  onClose: () => void;
}) {
  const { t, i18n } = useTranslation("platform");
  const { copied, copy } = useCopy();
  const shownZone = shownTimeZone(zone, platformTimeZone);

  return (
    <>
      <DialogTitle id={titleId}>{t("codeTitle")}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} data-print>
          <Typography>
            {t("codeIntro", {
              expires: formatDateTime(invitation.expiresAt, shownZone, i18n.language),
              zone: shownZone,
            })}
          </Typography>
          <Box component="dl" sx={{ m: 0, display: "grid", gap: 1 }}>
            <Typography component="dt" color="text.secondary">
              {t("signInName")}
            </Typography>
            <Typography component="dd" sx={{ m: 0, fontSize: 20, overflowWrap: "anywhere" }}>
              {invitation.signInName}
            </Typography>
            <Typography component="dt" color="text.secondary">
              {t("activationCode")}
            </Typography>
            <Typography
              component="dd"
              sx={{
                m: 0,
                fontFamily: "ui-monospace, SFMono-Regular, Consolas, monospace",
                fontSize: 22,
                overflowWrap: "anywhere",
              }}
            >
              {invitation.activationCode}
            </Typography>
          </Box>
        </Stack>
      </DialogContent>
      <DialogActions sx={{ flexWrap: "wrap", gap: 1 }}>
        <Button onClick={() => void copy(`${invitation.signInName}\n${invitation.activationCode}`)}>
          {copied ? t("copied") : t("copy")}
        </Button>
        <Button onClick={() => window.print()}>{t("print")}</Button>
        <Button variant="contained" onClick={onClose}>
          {t("done")}
        </Button>
      </DialogActions>
    </>
  );
}

export function StatusDialog({
  company,
  onClose,
  onChanged,
}: {
  company: Company;
  onClose: () => void;
  onChanged: () => void;
}) {
  const { t } = useTranslation("platform");
  const { api } = useServices();
  const titleId = useId();
  const [failure, setFailure] = useState<Failure>();
  const [busy, setBusy] = useState(false);
  const suspending = company.status === "Active";

  const confirm = async () => {
    setBusy(true);
    setFailure(undefined);
    try {
      const options = { params: { path: { id: company.id } } };
      const { error, response } = suspending
        ? await api.POST("/api/v1/platform/tenants/{id}/suspend", options)
        : await api.POST("/api/v1/platform/tenants/{id}/resume", options);
      if (response.ok) {
        onChanged();
        return;
      }

      setFailure(failureOf(response, error));
    } catch (error) {
      setFailure(failureFromError(error));
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog open onClose={onClose} aria-labelledby={titleId}>
      <DialogTitle id={titleId}>
        {suspending
          ? t("suspendTitle", { company: company.name })
          : t("resumeTitle", { company: company.name })}
      </DialogTitle>
      <DialogContent>
        <Stack spacing={2}>
          {failure !== undefined && <ProblemAlert failure={failure} />}
          <Alert severity={suspending ? "warning" : "info"}>
            {suspending ? t("suspendBody") : t("resumeBody")}
          </Alert>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t("cancel")}</Button>
        <Button
          variant="contained"
          color={suspending ? "error" : "primary"}
          disabled={busy}
          onClick={() => void confirm()}
        >
          {suspending ? t("suspend") : t("resume")}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
