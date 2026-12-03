import Box from "@mui/material/Box";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Container from "@mui/material/Container";
import Divider from "@mui/material/Divider";
import Link from "@mui/material/Link";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import { useQuery } from "@tanstack/react-query";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link as RouterLink, useSearchParams } from "react-router";
import { FailureError, failureFromError, failureOf } from "../api/problems";
import { useServices } from "../app/services";
import { displayTimeZone, platformTimeZone, useSession } from "../auth/session";
import {
  daysOf,
  formatCalendarDate,
  formatPeriod,
  isCalendarDate,
  isPeriodView,
  periodOf,
  todayIn,
  type Period,
  type PeriodView,
} from "../format/calendar";
import { shownTimeZone } from "../format/dateTime";
import { LoadFailure, Loading } from "../layout/LoadState";
import { PeriodControls } from "../layout/PeriodControls";
import { timesheetQueryKey, type Shift, type TimesheetDay } from "./clocking";
import { MonthGrid } from "./MonthGrid";
import { ShiftChips, useDuration, useShiftTimes } from "./ShiftParts";

export function TimesheetPage() {
  const { t, i18n } = useTranslation("clock");
  const { api } = useServices();
  const { data: session } = useSession();
  const [params, setParams] = useSearchParams();
  const zone = session === undefined ? platformTimeZone : displayTimeZone(session);
  const [today] = useState(() => todayIn(zone));
  const headingId = useId();
  const requestedView = params.get("view");
  const requestedDate = params.get("date");
  const view: PeriodView = isPeriodView(requestedView) ? requestedView : "month";
  const date = isCalendarDate(requestedDate) ? requestedDate : today;
  const period = periodOf(view, date);
  const duration = useDuration();
  const sheet = useQuery({
    queryKey: [...timesheetQueryKey, period.from, period.to],
    queryFn: async () => {
      const { data, error, response } = await api.GET("/api/v1/me/timesheet", {
        params: { query: { from: period.from, to: period.to } },
      });
      if (data === undefined) {
        throw new FailureError(failureOf(response, error));
      }

      return data;
    },
  });

  const go = (nextView: PeriodView, nextDate: string) =>
    setParams({ view: nextView, date: nextDate });
  const shownZone = shownTimeZone(sheet.data?.timeZone ?? platformTimeZone, platformTimeZone);

  return (
    <Container maxWidth="md" sx={{ py: 3 }}>
      <Stack spacing={2.5}>
        <Typography variant="h4" component="h1">
          {t("timesheet.title")}
        </Typography>
        <PeriodControls view={view} date={date} zone={zone} onChange={go} />
        <Typography id={headingId} variant="h5" component="h2" aria-live="polite">
          {formatPeriod(view, period, i18n.language)}
        </Typography>
        {sheet.data === undefined ? (
          sheet.error === null ? (
            <Loading />
          ) : (
            <LoadFailure
              failure={failureFromError(sheet.error)}
              onRetry={() => void sheet.refetch()}
            />
          )
        ) : (
          <>
            <Card variant="outlined">
              <CardContent
                sx={{ display: "flex", justifyContent: "space-between", alignItems: "baseline" }}
              >
                <Typography variant="h6" component="p">
                  {t("timesheet.total")}
                </Typography>
                <Typography variant="h5" component="p" sx={{ fontVariantNumeric: "tabular-nums" }}>
                  {duration(sheet.data.totalSeconds)}
                </Typography>
              </CardContent>
            </Card>
            {view === "month" ? (
              <>
                <MonthGrid
                  period={period}
                  chosen={date}
                  today={today}
                  days={sheet.data.days}
                  labelledBy={headingId}
                  onChoose={(chosen) =>
                    setParams({ view: "month", date: chosen }, { replace: true })
                  }
                />
                <Days
                  period={periodOf("day", date)}
                  days={sheet.data.days.filter((day) => day.date === date)}
                  zone={shownZone}
                />
              </>
            ) : (
              <Days period={period} days={sheet.data.days} zone={shownZone} />
            )}
          </>
        )}
      </Stack>
    </Container>
  );
}

function Days({
  period,
  days,
  zone,
}: {
  period: Period;
  days: readonly TimesheetDay[];
  zone: string;
}) {
  const { t } = useTranslation("clock");
  const byDate = new Map(days.map((day) => [day.date, day]));
  const shown = daysOf(period);
  const anyVoided = days.some((day) => day.shifts.some((shift) => shift.status === "Voided"));

  if (shown.length === 0) {
    return <Typography color="text.secondary">{t("timesheet.noShifts")}</Typography>;
  }

  return (
    <Stack spacing={1.5}>
      {shown.map((date) => (
        <Day key={date} date={date} day={byDate.get(date)} zone={zone} />
      ))}
      {anyVoided && (
        <Typography variant="body2" color="text.secondary">
          {t("timesheet.voidedNote")}
        </Typography>
      )}
    </Stack>
  );
}

function Day({ date, day, zone }: { date: string; day: TimesheetDay | undefined; zone: string }) {
  const { t, i18n } = useTranslation("clock");
  const duration = useDuration();
  const shifts = day?.shifts ?? [];
  const label = formatCalendarDate(date, i18n.language, {
    weekday: "long",
    day: "numeric",
    month: "long",
  });

  return (
    <Card variant="outlined">
      <CardContent>
        <Stack
          direction="row"
          sx={{ justifyContent: "space-between", alignItems: "baseline", gap: 2 }}
        >
          <Typography variant="h6" component="h3">
            {label}
          </Typography>
          <Typography sx={{ fontVariantNumeric: "tabular-nums" }}>
            {duration(day?.totalSeconds ?? 0)}
          </Typography>
        </Stack>
        {shifts.length === 0 ? (
          <Typography color="text.secondary">{t("timesheet.noShifts")}</Typography>
        ) : (
          <Stack divider={<Divider flexItem />} spacing={1} sx={{ mt: 1 }}>
            {shifts.map((shift) => (
              <ShiftRow key={shift.shiftId} shift={shift} dateLabel={label} zone={zone} />
            ))}
          </Stack>
        )}
      </CardContent>
    </Card>
  );
}

function ShiftRow({ shift, dateLabel, zone }: { shift: Shift; dateLabel: string; zone: string }) {
  const { t } = useTranslation("clock");
  const times = useShiftTimes(zone);
  const duration = useDuration();

  return (
    <Box
      sx={{
        display: "grid",
        gridTemplateColumns: "1fr auto",
        columnGap: 2,
        rowGap: 0.75,
        alignItems: "center",
      }}
    >
      <Typography
        sx={{
          fontVariantNumeric: "tabular-nums",
          textDecoration: shift.status === "Voided" ? "line-through" : "none",
        }}
      >
        {times(shift)}
      </Typography>
      <Typography
        sx={{
          fontVariantNumeric: "tabular-nums",
          textAlign: "right",
          textDecoration: shift.status === "Voided" ? "line-through" : "none",
        }}
      >
        {shift.durationSeconds === null ? "" : duration(shift.durationSeconds)}
      </Typography>
      <ShiftChips shift={shift} />
      <Link
        component={RouterLink}
        to={`/shifts/${shift.shiftId}`}
        aria-label={t("shift.historyAt", { date: dateLabel, times: times(shift) })}
        sx={{ justifySelf: "end" }}
      >
        {t("clock.history")}
      </Link>
    </Box>
  );
}
