import AddOutlined from "@mui/icons-material/AddOutlined";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Container from "@mui/material/Container";
import Paper from "@mui/material/Paper";
import Stack from "@mui/material/Stack";
import type { Theme } from "@mui/material/styles";
import Table from "@mui/material/Table";
import TableBody from "@mui/material/TableBody";
import TableCell from "@mui/material/TableCell";
import TableContainer from "@mui/material/TableContainer";
import TableHead from "@mui/material/TableHead";
import TableRow from "@mui/material/TableRow";
import Typography from "@mui/material/Typography";
import useMediaQuery from "@mui/material/useMediaQuery";
import { useInfiniteQuery, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link as RouterLink, useSearchParams } from "react-router";
import { FailureError, failureFromError, failureOf } from "../api/problems";
import { useServices } from "../app/services";
import { displayTimeZone, platformTimeZone, useSession } from "../auth/session";
import { ShiftChips, useDuration, useShiftTimes } from "../clock/ShiftParts";
import {
  formatCalendarDate,
  formatPeriod,
  isCalendarDate,
  isPeriodView,
  periodOf,
  todayIn,
  type PeriodView,
} from "../format/calendar";
import { shownTimeZone } from "../format/dateTime";
import { LoadFailure, Loading } from "../layout/LoadState";
import { PeriodControls } from "../layout/PeriodControls";
import {
  peopleQuery,
  personName,
  reachedPerson,
  reachedTeam,
  teamQueryKey,
  type TeamShift,
} from "./people";
import { AddShiftDialog, CorrectShiftDialog, VoidShiftDialog } from "./ShiftDialogs";
import { FlagFilter, isShiftFlag, PersonFilter, TeamFilter } from "./TeamFilters";
import { TeamTabs } from "./TeamTabs";

type Open =
  { kind: "add" } | { kind: "correct"; item: TeamShift } | { kind: "void"; item: TeamShift };

type Notice = "added" | "corrected" | "voided";

export function TeamShiftsPage() {
  const { t, i18n } = useTranslation("team");
  const { api } = useServices();
  const queryClient = useQueryClient();
  const { data: session } = useSession();
  const [params, setParams] = useSearchParams();
  const sessionZone = session === undefined ? platformTimeZone : displayTimeZone(session);
  const [today] = useState(() => todayIn(sessionZone));
  const [open, setOpen] = useState<Open>();
  const [notice, setNotice] = useState<Notice>();
  const [focusShift, setFocusShift] = useState<string>();
  const focused = useRef(false);
  const noticeRef = useRef<HTMLOutputElement>(null);
  const requestedView = params.get("view");
  const requestedDate = params.get("date");
  const requestedFlag = params.get("flag");
  const view: PeriodView = isPeriodView(requestedView) ? requestedView : "week";
  const date = isCalendarDate(requestedDate) ? requestedDate : today;
  const flag = isShiftFlag(requestedFlag) ? requestedFlag : undefined;
  const period = periodOf(view, date);
  const people = useQuery(peopleQuery(api));
  const team = reachedTeam(people.data, params.get("team"));
  const person = reachedPerson(people.data, params.get("person"));
  const shifts = useInfiniteQuery({
    queryKey: [...teamQueryKey, "shifts", period.from, period.to, team, person, flag],
    initialPageParam: undefined as string | undefined,
    queryFn: async ({ pageParam }) => {
      const { data, error, response } = await api.GET("/api/v1/attendance/shifts", {
        params: {
          query: {
            from: period.from,
            to: period.to,
            ...(team === undefined ? {} : { teamId: team }),
            ...(person === undefined ? {} : { employeeId: person }),
            ...(flag === undefined ? {} : { flag }),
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
    enabled: people.data !== undefined,
  });
  const zone = shownTimeZone(shifts.data?.pages[0]?.timeZone ?? sessionZone, platformTimeZone);
  const items = shifts.data?.pages.flatMap((page) => page.items) ?? [];
  const failure = people.error ?? shifts.error;
  const back = `/team/shifts?${params.toString()}`;

  useEffect(() => {
    if (notice !== undefined) {
      noticeRef.current?.focus();
    }
  }, [notice]);

  const update = (changes: Record<string, string | undefined>) => {
    setFocusShift(undefined);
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

  const saved = (done: Notice) => {
    setFocusShift(undefined);
    setOpen(undefined);
    setNotice(done);
    void queryClient.invalidateQueries({ queryKey: teamQueryKey });
    void queryClient.invalidateQueries({ queryKey: ["me"] });
    void queryClient.invalidateQueries({ queryKey: ["shift-history"] });
  };

  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: teamQueryKey });
  };

  const closed = () => {
    setOpen(undefined);
    refresh();
  };

  const loadMore = async () => {
    const shown = items.length;
    const result = await shifts.fetchNextPage();
    const loaded = result.data?.pages.flatMap((page) => page.items) ?? [];
    focused.current = false;
    setFocusShift(loaded[shown]?.shift.shiftId);
  };

  const focusFirstNew = (element: HTMLElement | null) => {
    if (element !== null && !focused.current) {
      focused.current = true;
      element.focus();
    }
  };

  return (
    <Container maxWidth="lg" sx={{ py: 3 }}>
      <Stack spacing={2.5}>
        <TeamTabs />
        <Stack
          direction="row"
          useFlexGap
          sx={{ gap: 1.5, flexWrap: "wrap", alignItems: "center", justifyContent: "space-between" }}
        >
          <Typography variant="h4" component="h1">
            {t("shifts.title")}
          </Typography>
          <Button
            variant="contained"
            startIcon={<AddOutlined />}
            disabled={people.data === undefined}
            onClick={() => {
              setNotice(undefined);
              setOpen({ kind: "add" });
            }}
          >
            {t("shifts.add")}
          </Button>
        </Stack>
        <PeriodControls
          view={view}
          date={date}
          zone={zone}
          onChange={(nextView, nextDate) => update({ view: nextView, date: nextDate })}
        />
        {people.data !== undefined && (
          <Stack direction={{ xs: "column", sm: "row" }} useFlexGap sx={{ gap: 1.5 }}>
            {people.data.teams.length > 1 && (
              <TeamFilter
                people={people.data}
                value={team}
                onChange={(chosen) =>
                  update({
                    team: chosen,
                    person:
                      chosen === undefined ||
                      people.data.people.some(
                        (entry) => entry.employeeId === person && entry.teamId === chosen,
                      )
                        ? person
                        : undefined,
                  })
                }
              />
            )}
            <PersonFilter
              people={people.data}
              team={team}
              value={person}
              onChange={(chosen) => update({ person: chosen })}
            />
            <FlagFilter value={flag} onChange={(chosen) => update({ flag: chosen })} />
          </Stack>
        )}
        <Typography variant="h5" component="h2" aria-live="polite">
          {formatPeriod(view, period, i18n.language)}
        </Typography>
        <Box component="output" ref={noticeRef} tabIndex={-1} aria-live="off">
          {notice !== undefined && (
            <Alert
              severity="success"
              role="none"
              onClose={() => {
                setNotice(undefined);
                noticeRef.current?.focus();
              }}
              closeText={t("close", { ns: "common" })}
            >
              {t(`shifts.${notice}`)}
            </Alert>
          )}
        </Box>
        {shifts.data === undefined ? (
          failure === null ? (
            <Loading />
          ) : (
            <LoadFailure
              failure={failureFromError(failure)}
              onRetry={() => void (people.error === null ? shifts.refetch() : people.refetch())}
            />
          )
        ) : items.length === 0 ? (
          <Typography color="text.secondary">{t("shifts.none")}</Typography>
        ) : (
          <>
            <ShiftList
              items={items}
              teams={new Map(people.data?.teams.map((entry) => [entry.id, entry.name]))}
              zone={zone}
              back={back}
              focusShift={focusShift}
              focusRef={focusFirstNew}
              onCorrect={(item) => {
                setNotice(undefined);
                setOpen({ kind: "correct", item });
              }}
              onVoid={(item) => {
                setNotice(undefined);
                setOpen({ kind: "void", item });
              }}
            />
            {shifts.hasNextPage && (
              <Button
                variant="outlined"
                sx={{ alignSelf: "center" }}
                disabled={shifts.isFetchingNextPage}
                onClick={() => void loadMore()}
              >
                {shifts.isFetchingNextPage ? t("loading", { ns: "common" }) : t("shifts.more")}
              </Button>
            )}
          </>
        )}
        <Typography variant="body2" color="text.secondary">
          {t("zone", { zone })}
        </Typography>
      </Stack>
      {open?.kind === "add" && people.data !== undefined && (
        <AddShiftDialog
          people={people.data}
          person={person}
          zone={zone}
          actor={session?.userId ?? ""}
          onClose={closed}
          onUnsettled={refresh}
          onSaved={() => saved("added")}
        />
      )}
      {open?.kind === "correct" && (
        <CorrectShiftDialog
          item={open.item}
          zone={zone}
          actor={session?.userId ?? ""}
          onClose={closed}
          onUnsettled={refresh}
          onSaved={() => saved("corrected")}
        />
      )}
      {open?.kind === "void" && (
        <VoidShiftDialog
          item={open.item}
          zone={zone}
          actor={session?.userId ?? ""}
          onClose={closed}
          onUnsettled={refresh}
          onSaved={() => saved("voided")}
        />
      )}
    </Container>
  );
}

type ListProps = {
  items: readonly TeamShift[];
  teams: ReadonlyMap<string, string>;
  zone: string;
  back: string;
  focusShift: string | undefined;
  focusRef: (element: HTMLElement | null) => void;
  onCorrect: (item: TeamShift) => void;
  onVoid: (item: TeamShift) => void;
};

function useRow(zone: string) {
  const { t, i18n } = useTranslation("team");
  const times = useShiftTimes(zone);
  const duration = useDuration();
  return (item: TeamShift) => {
    const name = personName(item);
    const day = formatCalendarDate(item.shift.workDate, i18n.language, {
      weekday: "short",
      day: "numeric",
      month: "short",
    });
    const span = times(item.shift);
    const labels = { name, date: day, times: span };
    return {
      name,
      day,
      span,
      duration: item.shift.durationSeconds === null ? "" : duration(item.shift.durationSeconds),
      voided: item.shift.status === "Voided",
      historyLabel: t("shifts.historyLabel", labels),
      correctLabel: t("shifts.correctLabel", labels),
      voidLabel: t("shifts.voidLabel", labels),
    };
  };
}

function Actions({
  item,
  row,
  back,
  onCorrect,
  onVoid,
}: {
  item: TeamShift;
  row: ReturnType<ReturnType<typeof useRow>>;
  back: string;
  onCorrect: (item: TeamShift) => void;
  onVoid: (item: TeamShift) => void;
}) {
  const { t } = useTranslation(["team", "clock"]);
  return (
    <Stack direction="row" useFlexGap sx={{ gap: 0.5, flexWrap: "wrap" }}>
      <Button
        component={RouterLink}
        to={`/shifts/${item.shift.shiftId}`}
        state={{ back }}
        aria-label={row.historyLabel}
      >
        {t("clock.history", { ns: "clock" })}
      </Button>
      {!row.voided && (
        <Button onClick={() => onCorrect(item)} aria-label={row.correctLabel}>
          {t("shifts.correct")}
        </Button>
      )}
      {!row.voided && (
        <Button color="error" onClick={() => onVoid(item)} aria-label={row.voidLabel}>
          {t("shifts.void")}
        </Button>
      )}
    </Stack>
  );
}

function struck(voided: boolean) {
  return {
    fontVariantNumeric: "tabular-nums",
    textDecoration: voided ? "line-through" : "none",
  };
}

function ShiftList({
  items,
  teams,
  zone,
  back,
  focusShift,
  focusRef,
  onCorrect,
  onVoid,
}: ListProps) {
  const { t } = useTranslation("team");
  const wide = useMediaQuery((theme: Theme) => theme.breakpoints.up("md"), { noSsr: true });
  const rowOf = useRow(zone);

  if (!wide) {
    return (
      <Stack spacing={1.5}>
        {items.map((item) => {
          const row = rowOf(item);
          const team = item.teamId === null ? undefined : teams.get(item.teamId);
          return (
            <Card
              key={item.shift.shiftId}
              variant="outlined"
              ref={item.shift.shiftId === focusShift ? focusRef : undefined}
              tabIndex={item.shift.shiftId === focusShift ? -1 : undefined}
            >
              <CardContent>
                <Stack spacing={0.75}>
                  <Stack
                    direction="row"
                    sx={{ justifyContent: "space-between", alignItems: "baseline", gap: 2 }}
                  >
                    <Typography variant="h6" component="h3">
                      {row.name}
                    </Typography>
                    <Typography sx={struck(row.voided)}>{row.duration}</Typography>
                  </Stack>
                  <Typography color="text.secondary">
                    {team === undefined
                      ? item.personnelNumber
                      : `${item.personnelNumber} · ${team}`}
                  </Typography>
                  <Typography sx={struck(row.voided)}>{`${row.day}, ${row.span}`}</Typography>
                  <ShiftChips shift={item.shift} />
                  <Actions
                    item={item}
                    row={row}
                    back={back}
                    onCorrect={onCorrect}
                    onVoid={onVoid}
                  />
                </Stack>
              </CardContent>
            </Card>
          );
        })}
      </Stack>
    );
  }

  return (
    <TableContainer component={Paper} variant="outlined">
      <Table aria-label={t("shifts.title")}>
        <TableHead>
          <TableRow>
            <TableCell>{t("shifts.person")}</TableCell>
            <TableCell>{t("shifts.day")}</TableCell>
            <TableCell>{t("shifts.times")}</TableCell>
            <TableCell align="right">{t("shifts.duration")}</TableCell>
            <TableCell>{t("shifts.marks")}</TableCell>
            <TableCell>{t("shifts.actions")}</TableCell>
          </TableRow>
        </TableHead>
        <TableBody>
          {items.map((item) => {
            const row = rowOf(item);
            const team = item.teamId === null ? undefined : teams.get(item.teamId);
            return (
              <TableRow
                key={item.shift.shiftId}
                ref={item.shift.shiftId === focusShift ? focusRef : undefined}
                tabIndex={item.shift.shiftId === focusShift ? -1 : undefined}
              >
                <TableCell>
                  <Typography sx={{ fontWeight: 500 }}>{row.name}</Typography>
                  <Typography variant="body2" color="text.secondary">
                    {team === undefined
                      ? item.personnelNumber
                      : `${item.personnelNumber} · ${team}`}
                  </Typography>
                </TableCell>
                <TableCell sx={{ whiteSpace: "nowrap" }}>{row.day}</TableCell>
                <TableCell sx={{ ...struck(row.voided), whiteSpace: "nowrap" }}>
                  {row.span}
                </TableCell>
                <TableCell align="right" sx={struck(row.voided)}>
                  {row.duration}
                </TableCell>
                <TableCell>
                  <ShiftChips shift={item.shift} />
                </TableCell>
                <TableCell>
                  <Actions
                    item={item}
                    row={row}
                    back={back}
                    onCorrect={onCorrect}
                    onVoid={onVoid}
                  />
                </TableCell>
              </TableRow>
            );
          })}
        </TableBody>
      </Table>
    </TableContainer>
  );
}
