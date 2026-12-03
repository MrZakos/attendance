import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Container from "@mui/material/Container";
import Link from "@mui/material/Link";
import Paper from "@mui/material/Paper";
import Stack from "@mui/material/Stack";
import type { Theme } from "@mui/material/styles";
import Table from "@mui/material/Table";
import TableBody from "@mui/material/TableBody";
import TableCell from "@mui/material/TableCell";
import TableContainer from "@mui/material/TableContainer";
import TableHead from "@mui/material/TableHead";
import TableRow from "@mui/material/TableRow";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import useMediaQuery from "@mui/material/useMediaQuery";
import { useInfiniteQuery } from "@tanstack/react-query";
import { Fragment, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link as RouterLink, useSearchParams } from "react-router";
import { FailureError, failureFromError, failureOf } from "../api/problems";
import type { components } from "../api/schema";
import { useServices } from "../app/services";
import { displayTimeZone, platformTimeZone, useSession } from "../auth/session";
import {
  formatPeriod,
  isCalendarDate,
  isPeriodView,
  periodOf,
  todayIn,
  type PeriodView,
} from "../format/calendar";
import { formatDateTime } from "../format/dateTime";
import { LoadFailure, Loading } from "../layout/LoadState";
import { LoadMore } from "../layout/LoadMore";
import { PeriodControls } from "../layout/PeriodControls";
import { useFirstNewFocus } from "../layout/useFirstNewFocus";
import { AdminTabs } from "./AdminTabs";
import {
  actorOf,
  auditActionGroupNames,
  auditActionGroups,
  detailsOf,
  entityOf,
  isAuditAction,
  isAuditActorFilter,
  type AuditAction,
} from "./audit";
import { adminQueryKey } from "./employees";

type AuditEvent = components["schemas"]["AuditEventResponse"];

function useAuditLabels() {
  const { t } = useTranslation("admin");

  return {
    actor: (event: AuditEvent) => {
      const actor = actorOf(event.actor);
      if (actor.kind === "user") {
        return event.actorName ?? t("audit.unknownAccount");
      }

      if (actor.kind === "operator") {
        return t("audit.operator");
      }

      if (actor.kind === "system") {
        return actor.job === undefined ? t("audit.system") : t(`audit.jobs.${actor.job}`);
      }

      return event.actor;
    },
    action: (action: string) => (isAuditAction(action) ? t(`audit.actions.${action}`) : action),
  };
}

export function AuditPage() {
  const { t, i18n } = useTranslation("admin");
  const { api } = useServices();
  const { data: session } = useSession();
  const [params, setParams] = useSearchParams();
  const zone = session === undefined ? platformTimeZone : displayTimeZone(session);
  const [today] = useState(() => todayIn(zone));
  const firstNew = useFirstNewFocus();
  const labels = useAuditLabels();
  const requestedView = params.get("view");
  const requestedDate = params.get("date");
  const requestedAction = params.get("action");
  const requestedActor = params.get("actor");
  const view: PeriodView = isPeriodView(requestedView) ? requestedView : "week";
  const date = isCalendarDate(requestedDate) ? requestedDate : today;
  const action = isAuditAction(requestedAction) ? requestedAction : undefined;
  const actor = isAuditActorFilter(requestedActor) ? requestedActor : undefined;
  const period = periodOf(view, date);
  const events = useInfiniteQuery({
    queryKey: [...adminQueryKey, "audit", period.from, period.to, action, actor],
    initialPageParam: undefined as string | undefined,
    queryFn: async ({ pageParam }) => {
      const { data, error, response } = await api.GET("/api/v1/audit-events", {
        params: {
          query: {
            from: period.from,
            to: period.to,
            ...(action === undefined ? {} : { action }),
            ...(actor === undefined ? {} : { actor }),
            ...(pageParam === undefined ? {} : { after: pageParam }),
          },
        },
      });
      if (data === undefined) {
        throw new FailureError(failureOf(response, error));
      }

      return data;
    },
    getNextPageParam: (last) => last.next ?? undefined,
  });
  const items = events.data?.pages.flatMap((page) => page.items) ?? [];
  const back = `/admin/audit${params.size > 0 ? `?${params.toString()}` : ""}`;
  const firstOfActor = items.find((item) => item.actor === actor);

  const update = (changes: Record<string, string | undefined>) => {
    firstNew.forget();
    const next = new URLSearchParams(params);
    for (const [name, value] of Object.entries(changes)) {
      if (value === undefined) {
        next.delete(name);
      } else {
        next.set(name, value);
      }
    }

    setParams(next);
  };

  const loadMore = async () => {
    const shown = items.length;
    const result = await events.fetchNextPage();
    const loaded = result.data?.pages.flatMap((page) => page.items) ?? [];
    firstNew.focusOnce(loaded[shown]?.id);
  };

  return (
    <Container maxWidth="lg" sx={{ py: 3 }}>
      <Stack spacing={2.5}>
        <AdminTabs />
        <Typography variant="h4" component="h1">
          {t("audit.title")}
        </Typography>
        <Typography color="text.secondary">{t("audit.intro")}</Typography>
        <PeriodControls
          view={view}
          date={date}
          zone={zone}
          onChange={(nextView, nextDate) => update({ view: nextView, date: nextDate })}
        />
        <ActionFilter value={action} onChange={(chosen) => update({ action: chosen })} />
        {actor !== undefined && (
          <Stack direction="row" useFlexGap sx={{ gap: 1, flexWrap: "wrap", alignItems: "center" }}>
            <Typography>
              {t("audit.onlyOne", {
                name:
                  firstOfActor === undefined ? t("audit.chosenPerson") : labels.actor(firstOfActor),
              })}
            </Typography>
            <Button onClick={() => update({ actor: undefined })}>{t("audit.everyone")}</Button>
          </Stack>
        )}
        <Typography variant="h5" component="h2" aria-live="polite">
          {formatPeriod(view, period, i18n.language)}
        </Typography>
        {events.data === undefined ? (
          events.error === null ? (
            <Loading />
          ) : (
            <LoadFailure
              failure={failureFromError(events.error)}
              onRetry={() => void events.refetch()}
            />
          )
        ) : items.length === 0 ? (
          <Typography color="text.secondary">{t("audit.none")}</Typography>
        ) : (
          <>
            <EventList
              items={items}
              zone={zone}
              back={back}
              filtered={actor !== undefined}
              focusEvent={firstNew.target}
              focusRef={firstNew.focusRef}
              onOnly={(chosen) => update({ actor: chosen })}
            />
            <LoadMore label={t("audit.more")} pages={events} onLoad={() => void loadMore()} />
          </>
        )}
        <Typography variant="body2" color="text.secondary">
          {t("audit.zone", { zone })}
        </Typography>
      </Stack>
    </Container>
  );
}

function ActionFilter({
  value,
  onChange,
}: {
  value: AuditAction | undefined;
  onChange: (action: AuditAction | undefined) => void;
}) {
  const { t } = useTranslation("admin");

  return (
    <TextField
      select
      label={t("audit.action")}
      value={value ?? ""}
      onChange={(event) =>
        onChange(isAuditAction(event.target.value) ? event.target.value : undefined)
      }
      slotProps={{ select: { native: true }, inputLabel: { shrink: true } }}
      sx={{ maxWidth: { sm: 420 } }}
    >
      <option value="">{t("audit.allActions")}</option>
      {auditActionGroupNames.map((group) => (
        <optgroup key={group} label={t(`audit.groups.${group}`)}>
          {auditActionGroups[group].map((option) => (
            <option key={option} value={option}>
              {t(`audit.actions.${option}`)}
            </option>
          ))}
        </optgroup>
      ))}
    </TextField>
  );
}

type ListProps = {
  items: readonly AuditEvent[];
  zone: string;
  back: string;
  filtered: boolean;
  focusEvent: string | undefined;
  focusRef: (element: HTMLElement | null) => void;
  onOnly: (actor: string) => void;
};

function Who({
  event,
  filtered,
  onOnly,
  stacked = false,
}: {
  event: AuditEvent;
  filtered: boolean;
  onOnly: (actor: string) => void;
  stacked?: boolean;
}) {
  const { t } = useTranslation("admin");
  const labels = useAuditLabels();
  const name = labels.actor(event);
  const kind = actorOf(event.actor).kind;

  return (
    <Stack
      direction={stacked ? "column" : "row"}
      useFlexGap
      sx={{
        gap: stacked ? 0 : 0.5,
        flexWrap: "wrap",
        alignItems: stacked ? "flex-start" : "center",
      }}
    >
      <Typography component="span" variant="inherit" sx={{ overflowWrap: "anywhere" }}>
        {name}
      </Typography>
      {!filtered && (kind === "user" || kind === "operator") && (
        <Button
          size="small"
          aria-label={`${t("audit.onlyThis")}: ${name}`}
          onClick={() => onOnly(event.actor)}
          sx={stacked ? { ml: "-5px" } : undefined}
        >
          {t("audit.onlyThis")}
        </Button>
      )}
    </Stack>
  );
}

function Subject({ entity, back }: { entity: string; back: string }) {
  const { t } = useTranslation("admin");
  const target = entityOf(entity);

  if (target.kind === "Shift") {
    return (
      <Link component={RouterLink} to={`/shifts/${target.id}`} state={{ back }}>
        {t("audit.openShift")}
      </Link>
    );
  }

  if (target.kind === "Employee") {
    return (
      <Link component={RouterLink} to={`/admin/employees/${target.id}`} state={{ back }}>
        {t("audit.openEmployee")}
      </Link>
    );
  }

  return (
    <Typography component="span" variant="inherit" sx={{ overflowWrap: "anywhere" }}>
      {target.kind === "other" ? entity : t(`audit.entities.${target.kind}`)}
    </Typography>
  );
}

function Details({ data, zone }: { data: unknown; zone: string }) {
  const { t, i18n } = useTranslation("admin");
  const details = detailsOf(data, (instant) => formatDateTime(instant, zone, i18n.language));
  if (details.length === 0) {
    return null;
  }

  return (
    <Box component="details">
      <Box component="summary" sx={{ cursor: "pointer", color: "primary.main", py: 0.5 }}>
        {t("audit.details")}
      </Box>
      <Box
        component="dl"
        sx={{
          m: 0,
          mt: 0.5,
          display: "grid",
          gridTemplateColumns: "auto 1fr",
          columnGap: 1.5,
          rowGap: 0.5,
        }}
      >
        {details.map((detail) => (
          <Fragment key={detail.name}>
            <Typography component="dt" variant="body2" sx={{ fontWeight: 500 }}>
              {detail.name}
            </Typography>
            <Typography component="dd" variant="body2" sx={{ m: 0, overflowWrap: "anywhere" }}>
              {detail.value}
            </Typography>
          </Fragment>
        ))}
      </Box>
    </Box>
  );
}

function EventList({ items, zone, back, filtered, focusEvent, focusRef, onOnly }: ListProps) {
  const { t, i18n } = useTranslation("admin");
  const labels = useAuditLabels();
  const wide = useMediaQuery((theme: Theme) => theme.breakpoints.up("md"), { noSsr: true });
  const when = (event: AuditEvent) => formatDateTime(event.at, zone, i18n.language);

  if (!wide) {
    return (
      <Stack spacing={1.5}>
        {items.map((event) => (
          <Card
            key={event.id}
            variant="outlined"
            ref={event.id === focusEvent ? focusRef : undefined}
            tabIndex={event.id === focusEvent ? -1 : undefined}
          >
            <CardContent>
              <Stack spacing={0.75}>
                <Typography variant="h6" component="h3">
                  {labels.action(event.action)}
                </Typography>
                <Typography color="text.secondary">{when(event)}</Typography>
                <Who event={event} filtered={filtered} onOnly={onOnly} />
                <Subject entity={event.entity} back={back} />
                <Details data={event.data} zone={zone} />
              </Stack>
            </CardContent>
          </Card>
        ))}
      </Stack>
    );
  }

  return (
    <TableContainer component={Paper} variant="outlined">
      <Table aria-label={t("audit.title")}>
        <TableHead>
          <TableRow>
            <TableCell>{t("audit.columns.at")}</TableCell>
            <TableCell>{t("audit.columns.action")}</TableCell>
            <TableCell>{t("audit.columns.actor")}</TableCell>
            <TableCell>{t("audit.columns.subject")}</TableCell>
            <TableCell>{t("audit.columns.details")}</TableCell>
          </TableRow>
        </TableHead>
        <TableBody>
          {items.map((event) => (
            <TableRow
              key={event.id}
              ref={event.id === focusEvent ? focusRef : undefined}
              tabIndex={event.id === focusEvent ? -1 : undefined}
              sx={{ verticalAlign: "top" }}
            >
              <TableCell sx={{ whiteSpace: "nowrap" }}>{when(event)}</TableCell>
              <TableCell>{labels.action(event.action)}</TableCell>
              <TableCell>
                <Who event={event} filtered={filtered} onOnly={onOnly} stacked />
              </TableCell>
              <TableCell>
                <Subject entity={event.entity} back={back} />
              </TableCell>
              <TableCell>
                <Details data={event.data} zone={zone} />
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </TableContainer>
  );
}
