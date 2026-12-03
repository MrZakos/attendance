import { zodResolver } from "@hookform/resolvers/zod";
import DownloadOutlined from "@mui/icons-material/DownloadOutlined";
import LockOpenOutlined from "@mui/icons-material/LockOpenOutlined";
import LockOutlined from "@mui/icons-material/LockOutlined";
import Alert from "@mui/material/Alert";
import AlertTitle from "@mui/material/AlertTitle";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Chip from "@mui/material/Chip";
import Container from "@mui/material/Container";
import Dialog from "@mui/material/Dialog";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import { useQuery } from "@tanstack/react-query";
import { useId, useState } from "react";
import { useForm } from "react-hook-form";
import { useTranslation } from "react-i18next";
import { useSearchParams } from "react-router";
import { FailureError, failureFromError, failureOf, type Failure } from "../api/problems";
import type { components } from "../api/schema";
import { markRejectedFields } from "../app/rejectedFields";
import { attachmentNameOf, saveFile } from "../app/saveFile";
import { useServices } from "../app/services";
import { z } from "../app/validation";
import { ProblemAlert } from "../auth/ProblemAlert";
import { displayTimeZone, platformTimeZone, useSession } from "../auth/session";
import { formatPeriod, isCalendarDate, movePeriod, periodOf, todayIn } from "../format/calendar";
import { ConfirmDialog } from "../layout/ConfirmDialog";
import { LoadFailure, Loading } from "../layout/LoadState";
import { Notice } from "../layout/Notice";
import { PeriodControls } from "../layout/PeriodControls";
import { AdminTabs } from "./AdminTabs";
import { adminQueryKey } from "./employees";

type MonthStatus = components["schemas"]["PayrollMonthStatus"];

type Format = "csv" | "xlsx";

const reasonForm = z.object({
  reason: z
    .string()
    .trim()
    .min(1)
    .max(500)
    .regex(/^[^\r\n]*$/),
});

type ReasonForm = z.infer<typeof reasonForm>;

export function PayrollPage() {
  const { t, i18n } = useTranslation("admin");
  const { api } = useServices();
  const { data: session } = useSession();
  const [params, setParams] = useSearchParams();
  const zone = session === undefined ? platformTimeZone : displayTimeZone(session);
  const [lastMonth] = useState(() => movePeriod("month", todayIn(zone), -1));
  const [open, setOpen] = useState<"lock" | "reopen">();
  const [notice, setNotice] = useState<{
    answer: MonthStatus;
    period: ReturnType<typeof periodOf>;
  }>();
  const [said, setSaid] = useState(0);
  const requestedDate = params.get("date");
  const period = periodOf("month", isCalendarDate(requestedDate) ? requestedDate : lastMonth);
  const month = period.from.slice(0, 7);
  const year = Number(period.from.slice(0, 4));
  const monthName = formatPeriod("month", period, i18n.language);
  const months = useQuery({
    queryKey: [...adminQueryKey, "payroll", year],
    queryFn: async () => {
      const { data, error, response } = await api.GET("/api/v1/months", {
        params: { query: { year } },
      });
      if (data === undefined) {
        throw new FailureError(failureOf(response, error));
      }

      return data;
    },
  });
  const status = months.data?.find((entry) => entry.month === month)?.status;

  const answered = (answer: MonthStatus) => {
    setOpen(undefined);
    setNotice({ answer, period });
    setSaid((count) => count + 1);
    void months.refetch();
  };

  const lock = async (): Promise<Failure | undefined> => {
    const { data, error, response } = await api.POST("/api/v1/months/{month}/lock", {
      params: { path: { month } },
    });
    if (data === undefined) {
      return failureOf(response, error);
    }

    answered(data.status);
    return undefined;
  };

  return (
    <Container maxWidth="md" sx={{ py: 3 }}>
      <Stack spacing={2.5}>
        <AdminTabs />
        <Typography variant="h4" component="h1">
          {t("payroll.title")}
        </Typography>
        <Alert severity="info">
          <AlertTitle>{t("payroll.sampleTitle")}</AlertTitle>
          {t("payroll.sampleBody")}
        </Alert>
        <PeriodControls
          view="month"
          views={["month"]}
          date={period.from}
          zone={zone}
          onChange={(_, date) => {
            setNotice(undefined);
            setParams({ date: periodOf("month", date).from });
          }}
        />
        <Notice
          key={said}
          message={
            notice === undefined
              ? undefined
              : t(notice.answer === "Locked" ? "payroll.lockAnswered" : "payroll.reopenAnswered", {
                  month: formatPeriod("month", notice.period, i18n.language),
                })
          }
          onClose={() => setNotice(undefined)}
        />
        <Card variant="outlined">
          <CardContent>
            <Stack spacing={2}>
              <Stack
                direction="row"
                useFlexGap
                sx={{ gap: 1.5, flexWrap: "wrap", alignItems: "center" }}
              >
                <Typography variant="h5" component="h2" aria-live="polite">
                  {monthName}
                </Typography>
                {status !== undefined && (
                  <Chip
                    icon={status === "Locked" ? <LockOutlined /> : <LockOpenOutlined />}
                    label={t(`payroll.status.${status}`)}
                    variant="outlined"
                  />
                )}
              </Stack>
              {months.error !== null && months.data === undefined ? (
                <LoadFailure
                  failure={failureFromError(months.error)}
                  onRetry={() => void months.refetch()}
                />
              ) : months.data === undefined ? (
                <Loading />
              ) : null}
              <Typography>{t("payroll.lockBody")}</Typography>
              <Stack direction="row" useFlexGap sx={{ gap: 1.5, flexWrap: "wrap" }}>
                <Button
                  variant="contained"
                  startIcon={<LockOutlined />}
                  onClick={() => {
                    setNotice(undefined);
                    setOpen("lock");
                  }}
                >
                  {t("payroll.lock")}
                </Button>
                <Button
                  variant="outlined"
                  startIcon={<LockOpenOutlined />}
                  onClick={() => {
                    setNotice(undefined);
                    setOpen("reopen");
                  }}
                >
                  {t("payroll.reopen")}
                </Button>
              </Stack>
            </Stack>
          </CardContent>
        </Card>
        <ExportCard month={month} />
      </Stack>
      {open === "lock" && (
        <ConfirmDialog
          title={t("payroll.lockTitle", { month: monthName })}
          body={t("payroll.lockConfirm")}
          confirm={t("payroll.lock")}
          busyLabel={t("payroll.working")}
          danger={false}
          onConfirm={lock}
          onClose={() => setOpen(undefined)}
        />
      )}
      {open === "reopen" && (
        <ReopenDialog
          month={month}
          monthName={monthName}
          onDone={answered}
          onClose={() => setOpen(undefined)}
        />
      )}
    </Container>
  );
}

function ReopenDialog({
  month,
  monthName,
  onDone,
  onClose,
}: {
  month: string;
  monthName: string;
  onDone: (answer: MonthStatus) => void;
  onClose: () => void;
}) {
  const { t } = useTranslation("admin");
  const { api } = useServices();
  const titleId = useId();
  const [failure, setFailure] = useState<Failure>();
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<ReasonForm>({ resolver: zodResolver(reasonForm), defaultValues: { reason: "" } });
  const reason = register("reason");

  const submit = handleSubmit(async (values) => {
    setFailure(undefined);
    try {
      const { data, error, response } = await api.POST("/api/v1/months/{month}/reopen", {
        params: { path: { month } },
        body: { reason: values.reason },
      });
      if (data !== undefined) {
        onDone(data.status);
        return;
      }

      if (!markRejectedFields(error, ["reason"], setError)) {
        setFailure(failureOf(response, error));
      }
    } catch (error) {
      setFailure(failureFromError(error));
    }
  });

  return (
    <Dialog
      open
      onClose={isSubmitting ? undefined : onClose}
      aria-labelledby={titleId}
      fullWidth
      maxWidth="sm"
    >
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
        <DialogTitle id={titleId}>{t("payroll.reopenTitle", { month: monthName })}</DialogTitle>
        <DialogContent>
          <Stack spacing={2.5} sx={{ pt: 1 }}>
            {failure !== undefined && <ProblemAlert failure={failure} />}
            <TextField
              {...reason}
              inputRef={reason.ref}
              label={t("payroll.reason")}
              required
              error={errors.reason !== undefined}
              helperText={
                errors.reason === undefined ? t("payroll.reasonHint") : t("payroll.invalidReason")
              }
            />
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose} disabled={isSubmitting}>
            {t("payroll.cancel")}
          </Button>
          <Button
            type="submit"
            variant="contained"
            aria-disabled={isSubmitting}
            sx={isSubmitting ? { opacity: 0.65 } : undefined}
          >
            {isSubmitting ? t("payroll.working") : t("payroll.reopen")}
          </Button>
        </DialogActions>
      </Box>
    </Dialog>
  );
}

function ExportCard({ month }: { month: string }) {
  const { t } = useTranslation("admin");
  const { api } = useServices();
  const [busy, setBusy] = useState<Format>();
  const [failure, setFailure] = useState<Failure>();

  const download = async (format: Format) => {
    if (busy !== undefined) {
      return;
    }

    setBusy(format);
    setFailure(undefined);
    try {
      const { data, error, response } = await api.GET("/api/v1/months/{month}/export", {
        params: { path: { month }, query: { format } },
        parseAs: "blob",
      });
      if (data === undefined) {
        setFailure(failureOf(response, error));
        return;
      }

      saveFile(data, attachmentNameOf(response, `payroll-sample-${month}.${format}`));
    } catch (error) {
      setFailure(failureFromError(error));
    } finally {
      setBusy(undefined);
    }
  };

  return (
    <Card variant="outlined">
      <CardContent>
        <Stack spacing={2}>
          <Typography variant="h6" component="h2">
            {t("payroll.export")}
          </Typography>
          {failure !== undefined && <ProblemAlert failure={failure} />}
          <Typography>{t("payroll.exportBody")}</Typography>
          <Stack direction="row" useFlexGap sx={{ gap: 1.5, flexWrap: "wrap" }}>
            {(["csv", "xlsx"] as const).map((format) => (
              <Button
                key={format}
                variant="outlined"
                startIcon={<DownloadOutlined />}
                aria-disabled={busy !== undefined}
                sx={busy === undefined ? undefined : { opacity: 0.65 }}
                onClick={() => void download(format)}
              >
                {busy === format ? t("payroll.downloading") : t(`payroll.download.${format}`)}
              </Button>
            ))}
          </Stack>
        </Stack>
      </CardContent>
    </Card>
  );
}
