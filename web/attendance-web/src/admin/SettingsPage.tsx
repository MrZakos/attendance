import { zodResolver } from "@hookform/resolvers/zod";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Container from "@mui/material/Container";
import FormControlLabel from "@mui/material/FormControlLabel";
import FormHelperText from "@mui/material/FormHelperText";
import Stack from "@mui/material/Stack";
import Switch from "@mui/material/Switch";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import { queryOptions, useQuery, useQueryClient } from "@tanstack/react-query";
import { useId, useState } from "react";
import { Controller, useForm } from "react-hook-form";
import { useTranslation } from "react-i18next";
import type { ApiClient } from "../api/client";
import { FailureError, failureFromError, failureOf, type Failure } from "../api/problems";
import type { components } from "../api/schema";
import { versionTag } from "../api/versions";
import { markRejectedFields } from "../app/rejectedFields";
import { useServices } from "../app/services";
import { z } from "../app/validation";
import { ProblemAlert } from "../auth/ProblemAlert";
import { LoadFailure, Loading } from "../layout/LoadState";
import { Notice } from "../layout/Notice";
import { AdminTabs } from "./AdminTabs";
import { adminQueryKey } from "./employees";

type Settings = components["schemas"]["CompanySettingsResponse"] & { version: string };

const settingsForm = z.object({
  missingClockOutLimitHours: z.number().min(1).max(24),
  retentionYears: z.number().int().min(5).max(30),
  requireEmployeeMfa: z.boolean(),
});

type SettingsForm = z.infer<typeof settingsForm>;

const fields = ["missingClockOutLimitHours", "retentionYears", "requireEmployeeMfa"] as const;

function versionOf(response: Response): string {
  return (response.headers.get("ETag") ?? "").replace(/^"|"$/g, "");
}

export function settingsQuery(api: ApiClient) {
  return queryOptions({
    queryKey: [...adminQueryKey, "settings"],
    queryFn: async (): Promise<Settings> => {
      const { data, error, response } = await api.GET("/api/v1/company/settings");
      if (data === undefined) {
        throw new FailureError(failureOf(response, error));
      }

      return { ...data, version: versionOf(response) };
    },
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
  });
}

export function SettingsPage() {
  const { t } = useTranslation("admin");
  const { api } = useServices();
  const queryClient = useQueryClient();
  const settings = useQuery(settingsQuery(api));
  const [notice, setNotice] = useState<{ text: string; warning: boolean }>();
  const [said, setSaid] = useState(0);

  const say = (text: string, warning = false) => {
    setNotice({ text, warning });
    setSaid((count) => count + 1);
  };

  return (
    <Container maxWidth="md" sx={{ py: 3 }}>
      <Stack spacing={2.5}>
        <AdminTabs />
        <Typography variant="h4" component="h1">
          {t("settings.title")}
        </Typography>
        <Notice
          key={said}
          message={notice?.text}
          severity={notice?.warning === true ? "warning" : "success"}
          onClose={() => setNotice(undefined)}
        />
        {settings.data === undefined ? (
          settings.error === null ? (
            <Loading />
          ) : (
            <LoadFailure
              failure={failureFromError(settings.error)}
              onRetry={() => void settings.refetch()}
            />
          )
        ) : (
          <SettingsCard
            key={settings.data.version}
            settings={settings.data}
            onSaved={(next) => {
              if (next !== undefined) {
                queryClient.setQueryData(settingsQuery(api).queryKey, next);
              }

              say(next === undefined ? t("settings.unchanged") : t("settings.saved"));
            }}
            onStale={() => {
              void settings.refetch();
              say(t("settings.stale"), true);
            }}
          />
        )}
      </Stack>
    </Container>
  );
}

function SettingsCard({
  settings,
  onSaved,
  onStale,
}: {
  settings: Settings;
  onSaved: (next: Settings | undefined) => void;
  onStale: () => void;
}) {
  const { t } = useTranslation("admin");
  const { api } = useServices();
  const mfaHintId = useId();
  const [failure, setFailure] = useState<Failure>();
  const {
    register,
    control,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<SettingsForm>({
    resolver: zodResolver(settingsForm),
    defaultValues: {
      missingClockOutLimitHours: settings.missingClockOutLimitHours,
      retentionYears: settings.retentionYears,
      requireEmployeeMfa: settings.requireEmployeeMfa,
    },
  });
  const limit = register("missingClockOutLimitHours", { valueAsNumber: true });
  const retention = register("retentionYears", { valueAsNumber: true });

  const submit = handleSubmit(async (values) => {
    setFailure(undefined);
    const body = {
      ...(values.missingClockOutLimitHours === settings.missingClockOutLimitHours
        ? {}
        : { missingClockOutLimitHours: values.missingClockOutLimitHours }),
      ...(values.retentionYears === settings.retentionYears
        ? {}
        : { retentionYears: values.retentionYears }),
      ...(values.requireEmployeeMfa === settings.requireEmployeeMfa
        ? {}
        : { requireEmployeeMfa: values.requireEmployeeMfa }),
    };
    if (Object.keys(body).length === 0) {
      onSaved(undefined);
      return;
    }

    try {
      const { data, error, response } = await api.PATCH("/api/v1/company/settings", {
        params: { header: { "If-Match": versionTag(settings.version) } },
        body,
      });
      if (data !== undefined) {
        onSaved({ ...data, version: versionOf(response) });
        return;
      }

      if (response.status === 412) {
        onStale();
        return;
      }

      if (!markRejectedFields(error, fields, setError)) {
        setFailure(failureOf(response, error));
      }
    } catch (error) {
      setFailure(failureFromError(error));
    }
  });

  return (
    <Card variant="outlined">
      <CardContent>
        <Box
          component="form"
          noValidate
          onSubmit={(event) => {
            if (isSubmitting) {
              event.preventDefault();
              return;
            }

            void submit(event);
          }}
        >
          <Stack spacing={3}>
            {failure !== undefined && <ProblemAlert failure={failure} />}
            <TextField
              {...limit}
              inputRef={limit.ref}
              type="number"
              label={t("settings.limit")}
              required
              error={errors.missingClockOutLimitHours !== undefined}
              helperText={
                errors.missingClockOutLimitHours === undefined
                  ? t("settings.limitHint")
                  : t("settings.invalidLimit")
              }
              slotProps={{ htmlInput: { min: 1, max: 24, step: "any", inputMode: "decimal" } }}
            />
            <TextField
              {...retention}
              inputRef={retention.ref}
              type="number"
              label={t("settings.retention")}
              required
              error={errors.retentionYears !== undefined}
              helperText={
                errors.retentionYears === undefined
                  ? t("settings.retentionHint")
                  : t("settings.invalidRetention")
              }
              slotProps={{ htmlInput: { min: 5, max: 30, step: 1, inputMode: "numeric" } }}
            />
            <Box>
              <Controller
                control={control}
                name="requireEmployeeMfa"
                render={({ field }) => (
                  <FormControlLabel
                    control={
                      <Switch
                        checked={field.value}
                        onChange={(_, checked) => field.onChange(checked)}
                        onBlur={field.onBlur}
                        slotProps={{ input: { ref: field.ref, "aria-describedby": mfaHintId } }}
                      />
                    }
                    label={t("settings.mfa")}
                  />
                )}
              />
              <FormHelperText id={mfaHintId}>{t("settings.mfaHint")}</FormHelperText>
            </Box>
            <Box>
              <Button
                type="submit"
                variant="contained"
                aria-disabled={isSubmitting}
                sx={isSubmitting ? { opacity: 0.65 } : undefined}
              >
                {isSubmitting ? t("settings.saving") : t("settings.save")}
              </Button>
            </Box>
          </Stack>
        </Box>
      </CardContent>
    </Card>
  );
}
