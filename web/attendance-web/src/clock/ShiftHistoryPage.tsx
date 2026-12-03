import ArrowBack from "@mui/icons-material/ArrowBack";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Container from "@mui/material/Container";
import Divider from "@mui/material/Divider";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import { useQuery } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Link as RouterLink, useLocation, useParams } from "react-router";
import { FailureError, failureFromError, failureOf } from "../api/problems";
import type { components } from "../api/schema";
import { useServices } from "../app/services";
import { z } from "../app/validation";
import { formatCalendarDate } from "../format/calendar";
import { platformTimeZone } from "../auth/session";
import { formatDate, formatDateTime, formatTime, shownTimeZone } from "../format/dateTime";
import { LoadFailure, Loading } from "../layout/LoadState";
import { ShiftChips, useDuration, useShiftTimes } from "./ShiftParts";

type Correction = components["schemas"]["CorrectionResponse"];

const snapshotSchema = z.object({
  start: z.string().nullish(),
  end: z.string().nullish(),
  status: z.string().nullish(),
});

const returnState = z.object({
  back: z.string().regex(/^\/(?:team\/(?:presence|shifts)|admin\/audit)(?:\?|$)/),
});

export function ShiftHistoryPage() {
  const { t, i18n } = useTranslation("clock");
  const { api } = useServices();
  const { id = "" } = useParams();
  const { state } = useLocation();
  const returning = returnState.safeParse(state);
  const back = returning.success ? returning.data.back : undefined;
  const duration = useDuration();
  const history = useQuery({
    queryKey: ["shift-history", id],
    queryFn: async () => {
      const { data, error, response } = await api.GET("/api/v1/attendance/shifts/{id}/history", {
        params: { path: { id } },
      });
      if (data === undefined) {
        throw new FailureError(failureOf(response, error));
      }

      return data;
    },
  });
  const zone = shownTimeZone(
    history.data?.shift.clockIn.timeZone ?? platformTimeZone,
    platformTimeZone,
  );
  const times = useShiftTimes(zone);

  if (history.data === undefined) {
    return (
      <Container maxWidth="md" sx={{ py: 3 }}>
        {history.error === null ? (
          <Loading />
        ) : (
          <LoadFailure
            failure={failureFromError(history.error)}
            onRetry={() => void history.refetch()}
          />
        )}
      </Container>
    );
  }

  const { shift, punches, corrections } = history.data;
  const date = formatCalendarDate(shift.workDate, i18n.language, { dateStyle: "full" });

  return (
    <Container maxWidth="md" sx={{ py: 3 }}>
      <Stack spacing={2.5}>
        <Button
          component={RouterLink}
          to={back ?? `/timesheet?view=month&date=${shift.workDate}`}
          startIcon={<ArrowBack />}
          sx={{ alignSelf: "flex-start" }}
        >
          {back === undefined
            ? t("history.back")
            : back.startsWith("/admin/audit")
              ? t("history.backToAudit")
              : t("history.backToTeam")}
        </Button>
        <Typography variant="h4" component="h1">
          {t("history.title", { date })}
        </Typography>
        <Card variant="outlined">
          <CardContent>
            <Stack spacing={1}>
              <Stack
                direction="row"
                sx={{ justifyContent: "space-between", alignItems: "baseline", gap: 2 }}
              >
                <Typography variant="h6" component="p" sx={{ fontVariantNumeric: "tabular-nums" }}>
                  {times(shift)}
                </Typography>
                {shift.durationSeconds !== null && (
                  <Typography sx={{ fontVariantNumeric: "tabular-nums" }}>
                    {duration(shift.durationSeconds)}
                  </Typography>
                )}
              </Stack>
              <ShiftChips shift={shift} />
            </Stack>
          </CardContent>
        </Card>
        <Section title={t("history.punches")}>
          {punches.length === 0 ? (
            <Typography color="text.secondary">{t("history.noPunches")}</Typography>
          ) : (
            <Box component="ul" sx={{ m: 0, pl: 3 }}>
              {punches.map((punch) => (
                <li key={`${punch.kind} ${punch.at.utc}`}>
                  <Typography>
                    <strong>{t(`history.${punch.kind}`)}</strong>{" "}
                    {t("history.punch", {
                      time: formatTime(punch.at.utc, zone, i18n.language),
                      source: punch.at.source,
                    })}
                  </Typography>
                </li>
              ))}
            </Box>
          )}
        </Section>
        <Section title={t("history.corrections")}>
          {corrections.length === 0 ? (
            <Typography color="text.secondary">{t("history.noCorrections")}</Typography>
          ) : (
            <Stack divider={<Divider flexItem />} spacing={1.5}>
              {corrections.map((correction) => (
                <CorrectionEntry
                  key={`${correction.kind} ${correction.at}`}
                  correction={correction}
                  zone={zone}
                />
              ))}
            </Stack>
          )}
        </Section>
      </Stack>
    </Container>
  );
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <Card variant="outlined">
      <CardContent>
        <Typography variant="h6" component="h2" gutterBottom>
          {title}
        </Typography>
        {children}
      </CardContent>
    </Card>
  );
}

function CorrectionEntry({ correction, zone }: { correction: Correction; zone: string }) {
  const { t, i18n } = useTranslation("clock");
  const span = (value: unknown) => {
    const parsed = snapshotSchema.safeParse(value);
    if (!parsed.success || parsed.data.start === undefined || parsed.data.start === null) {
      return undefined;
    }

    const from = parsed.data.start;
    const start = formatDateTime(from, zone, i18n.language);
    const until = parsed.data.end ?? undefined;
    let times: string;
    if (until === undefined) {
      times =
        parsed.data.status === "Open"
          ? t("shift.untilNow", { start })
          : t("shift.noEnd", { start });
    } else {
      const sameDay =
        formatDate(from, zone, i18n.language) === formatDate(until, zone, i18n.language);
      const end = sameDay
        ? formatTime(until, zone, i18n.language)
        : formatDateTime(until, zone, i18n.language);
      times = t("shift.times", { start, end });
    }

    return parsed.data.status === "Voided" ? t("history.voidedSpan", { span: times }) : times;
  };
  const before = correction.before === null ? undefined : span(correction.before);
  const after = span(correction.after);

  return (
    <Stack spacing={0.5}>
      <Typography variant="subtitle1" component="h3" sx={{ fontWeight: 500 }}>
        {t(`history.${correction.kind}`)}
      </Typography>
      <Typography color="text.secondary">
        {t("history.madeBy", {
          when: formatDateTime(correction.at, zone, i18n.language),
          name: correction.actorName ?? t("history.unknownPerson"),
        })}
      </Typography>
      <Typography>{t("history.reason", { reason: correction.reason })}</Typography>
      {before !== undefined && <Typography>{t("history.beforeSpan", { span: before })}</Typography>}
      {after !== undefined && <Typography>{t("history.afterSpan", { span: after })}</Typography>}
    </Stack>
  );
}
