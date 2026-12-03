import Login from "@mui/icons-material/Login";
import Logout from "@mui/icons-material/Logout";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Container from "@mui/material/Container";
import Link from "@mui/material/Link";
import List from "@mui/material/List";
import ListItem from "@mui/material/ListItem";
import ListItemText from "@mui/material/ListItemText";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Link as RouterLink } from "react-router";
import { failureFromError, type Failure } from "../api/problems";
import { useServices } from "../app/services";
import { ProblemAlert } from "../auth/ProblemAlert";
import { useSession } from "../auth/session";
import { formatCalendarDate } from "../format/calendar";
import { formatElapsed, formatTime } from "../format/dateTime";
import { LoadFailure, Loading } from "../layout/LoadState";
import {
  clock,
  statusQuery,
  statusQueryKey,
  timesheetQueryKey,
  type ClockAction,
  type Shift,
} from "./clocking";
import { useDuration } from "./ShiftParts";
import { useNow } from "./useNow";

type Notice =
  { kind: "recorded"; text: string } | { kind: "failed"; failure: Failure; uncertain: boolean };

export function ClockPage() {
  const { t, i18n } = useTranslation("clock");
  const { api, queryClient } = useServices();
  const { data: session } = useSession();
  const status = useQuery(statusQuery(api));
  const duration = useDuration();
  const [pending, setPending] = useState<ClockAction>();
  const [notice, setNotice] = useState<Notice>();
  const [retryAt, setRetryAt] = useState<number>();
  const open = status.data?.openShift ?? null;
  const [now, refreshNow] = useNow(open !== null || retryAt !== undefined);
  const waitSeconds = retryAt === undefined ? 0 : Math.ceil((retryAt - now) / 1000);

  if (status.data === undefined) {
    return (
      <Container maxWidth="sm" sx={{ py: 3 }}>
        {status.error === null ? (
          <Loading />
        ) : (
          <LoadFailure
            failure={failureFromError(status.error)}
            onRetry={() => void status.refetch()}
          />
        )}
      </Container>
    );
  }

  const zone = status.data.timeZone;
  const action: ClockAction = open === null ? "clock-in" : "clock-out";
  const time = (instant: string) => formatTime(instant, zone, i18n.language);

  const recorded = (shift: Shift) =>
    shift.clockOut === null
      ? t("clock.recordedIn", { time: time(shift.clockIn.utc) })
      : t("clock.recordedOut", {
          time: time(shift.clockOut.utc),
          duration: duration(shift.durationSeconds ?? 0),
        });

  const press = async () => {
    const person = session?.userId;
    if (person === undefined || person === null) {
      return;
    }

    setPending(action);
    setNotice(undefined);
    setRetryAt(undefined);
    try {
      const outcome = await clock(api, person, action);
      if (outcome.kind === "recorded") {
        setNotice({ kind: "recorded", text: recorded(outcome.shift) });
        return;
      }

      setNotice({
        kind: "failed",
        failure: outcome.failure,
        uncertain: outcome.kind === "unsettled" && outcome.uncertain,
      });
      const seconds =
        outcome.failure.kind === "problem" ? outcome.failure.retryAfterSeconds : undefined;
      if (seconds !== undefined && seconds > 0) {
        setRetryAt(Date.now() + seconds * 1000);
      }
    } finally {
      refreshNow();
      setPending(undefined);
      await queryClient.invalidateQueries({ queryKey: statusQueryKey });
      await queryClient.invalidateQueries({ queryKey: timesheetQueryKey });
    }
  };

  const label =
    pending === "clock-in"
      ? t("clock.clockingIn")
      : pending === "clock-out"
        ? t("clock.clockingOut")
        : waitSeconds > 0
          ? t("clock.tryAgainIn", { seconds: waitSeconds })
          : open === null
            ? t("clock.clockIn")
            : t("clock.clockOut");

  return (
    <Container maxWidth="sm" sx={{ py: 3 }}>
      <Stack spacing={2.5}>
        <Typography variant="h4" component="h1">
          {t("clock.title")}
        </Typography>
        <Card variant="outlined">
          <CardContent>
            <Typography variant="h5" component="h2" gutterBottom>
              {open === null ? t("clock.clockedOut") : t("clock.clockedIn")}
            </Typography>
            {open !== null && (
              <>
                <Typography color="text.secondary">
                  {t("clock.since", { time: time(open.clockIn.utc), source: open.clockIn.source })}
                </Typography>
                <Typography color="text.secondary" sx={{ mt: 2 }}>
                  {t("clock.working")}
                </Typography>
                <Typography variant="h3" component="p" sx={{ fontVariantNumeric: "tabular-nums" }}>
                  {formatElapsed(now - Date.parse(open.clockIn.utc))}
                </Typography>
              </>
            )}
          </CardContent>
        </Card>
        <Box>
          <Button
            variant="contained"
            size="large"
            startIcon={open === null ? <Login /> : <Logout />}
            disabled={pending !== undefined || waitSeconds > 0}
            onClick={() => void press()}
            sx={{ minHeight: 56 }}
            fullWidth
          >
            {label}
          </Button>
          <Box
            component="output"
            aria-live="polite"
            sx={{ display: "block", mt: notice?.kind === "recorded" ? 2 : 0 }}
          >
            {notice?.kind === "recorded" && (
              <Alert severity="success" role="none">
                {notice.text}
              </Alert>
            )}
          </Box>
        </Box>
        {notice?.kind === "failed" && (
          <Stack spacing={1}>
            <ProblemAlert failure={notice.failure} />
            {notice.uncertain && (
              <Typography color="text.secondary">{t("clock.unsettled")}</Typography>
            )}
          </Stack>
        )}
        <Typography variant="body2" color="text.secondary">
          {t("clock.zone", { zone })}
        </Typography>
        {status.data.flaggedShifts.length > 0 && (
          <FlaggedShifts shifts={status.data.flaggedShifts} zone={zone} />
        )}
      </Stack>
    </Container>
  );
}

function FlaggedShifts({ shifts, zone }: { shifts: readonly Shift[]; zone: string }) {
  const { t, i18n } = useTranslation("clock");
  const dateOf = (shift: Shift) =>
    formatCalendarDate(shift.workDate, i18n.language, { dateStyle: "medium" });

  return (
    <Card variant="outlined">
      <CardContent>
        <Typography variant="h6" component="h2" gutterBottom>
          {t("clock.flaggedTitle")}
        </Typography>
        <Typography color="text.secondary">{t("clock.flaggedIntro")}</Typography>
        <List disablePadding>
          {shifts.map((shift) => (
            <ListItem
              key={shift.shiftId}
              disableGutters
              secondaryAction={
                <Link
                  component={RouterLink}
                  to={`/shifts/${shift.shiftId}`}
                  aria-label={t("shift.history", { date: dateOf(shift) })}
                >
                  {t("clock.history")}
                </Link>
              }
            >
              <ListItemText
                primary={t("clock.flaggedShift", {
                  date: dateOf(shift),
                  time: formatTime(shift.clockIn.utc, zone, i18n.language),
                })}
              />
            </ListItem>
          ))}
        </List>
      </CardContent>
    </Card>
  );
}
