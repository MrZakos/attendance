import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Container from "@mui/material/Container";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Link as RouterLink, useSearchParams } from "react-router";
import { FailureError, failureFromError, failureOf } from "../api/problems";
import { useServices } from "../app/services";
import { displayTimeZone, platformTimeZone, useSession } from "../auth/session";
import { useDuration } from "../clock/ShiftParts";
import { useNow } from "../clock/useNow";
import { formatTime, shownTimeZone } from "../format/dateTime";
import { LoadFailure, Loading } from "../layout/LoadState";
import { peopleQuery, personName, reachedTeam, teamQueryKey, type TeamShift } from "./people";
import { TeamFilter } from "./TeamFilters";
import { TeamTabs } from "./TeamTabs";

const refreshEvery = 60_000;

export function PresencePage() {
  const { t, i18n } = useTranslation("team");
  const { api } = useServices();
  const { data: session } = useSession();
  const [params, setParams] = useSearchParams();
  const people = useQuery(peopleQuery(api));
  const team = reachedTeam(people.data, params.get("team"));
  const presence = useQuery({
    queryKey: [...teamQueryKey, "presence", team ?? ""],
    queryFn: async () => {
      const { data, error, response } = await api.GET("/api/v1/attendance/presence", {
        params: { query: team === undefined ? {} : { teamId: team } },
      });
      if (data === undefined) {
        throw new FailureError(failureOf(response, error));
      }

      return data;
    },
    enabled: people.data !== undefined,
    refetchInterval: refreshEvery,
  });
  const zone = shownTimeZone(
    presence.data?.timeZone ??
      (session === undefined ? platformTimeZone : displayTimeZone(session)),
    platformTimeZone,
  );
  const teamNames = new Map(people.data?.teams.map((entry) => [entry.id, entry.name]));
  const back = params.size === 0 ? "/team/presence" : `/team/presence?${params.toString()}`;
  const [now] = useNow((presence.data?.people.length ?? 0) > 0);
  const failure = people.error ?? presence.error;

  return (
    <Container maxWidth="md" sx={{ py: 3 }}>
      <Stack spacing={2.5}>
        <TeamTabs />
        <Typography variant="h4" component="h1">
          {t("presence.title")}
        </Typography>
        {people.data !== undefined && people.data.teams.length > 1 && (
          <TeamFilter
            teams={people.data.teams}
            value={team}
            onChange={(chosen) => setParams(chosen === undefined ? {} : { team: chosen })}
          />
        )}
        {presence.data === undefined ? (
          failure === null ? (
            <Loading />
          ) : (
            <LoadFailure
              failure={failureFromError(failure)}
              onRetry={() => void (people.error === null ? presence.refetch() : people.refetch())}
            />
          )
        ) : (
          <>
            <Typography variant="h6" component="p" aria-live="polite">
              {presence.data.people.length === 0
                ? t("presence.none")
                : t("presence.count", { count: presence.data.people.length })}
            </Typography>
            <Stack spacing={1.5}>
              {presence.data.people.map((item) => (
                <PresentPerson
                  key={item.shift.shiftId}
                  item={item}
                  team={item.teamId === null ? undefined : teamNames.get(item.teamId)}
                  zone={zone}
                  now={now}
                  back={back}
                />
              ))}
            </Stack>
            <Typography variant="body2" color="text.secondary">
              {t("presence.asOf", {
                time: formatTime(
                  new Date(presence.dataUpdatedAt).toISOString(),
                  zone,
                  i18n.language,
                ),
              })}{" "}
              {t("zone", { zone })}
            </Typography>
          </>
        )}
      </Stack>
    </Container>
  );
}

function PresentPerson({
  item,
  team,
  zone,
  now,
  back,
}: {
  item: TeamShift;
  team: string | undefined;
  zone: string;
  now: number;
  back: string;
}) {
  const { t, i18n } = useTranslation(["team", "clock"]);
  const duration = useDuration();
  const since = formatTime(item.shift.clockIn.utc, zone, i18n.language);
  const name = personName(item);

  return (
    <Card variant="outlined">
      <CardContent>
        <Stack
          direction="row"
          sx={{ justifyContent: "space-between", alignItems: "baseline", gap: 2 }}
        >
          <Typography variant="h6" component="h2">
            {name}
          </Typography>
          <Typography sx={{ fontVariantNumeric: "tabular-nums" }}>
            {duration((now - Date.parse(item.shift.clockIn.utc)) / 1000)}
          </Typography>
        </Stack>
        <Typography color="text.secondary">
          {team === undefined ? item.personnelNumber : `${item.personnelNumber} · ${team}`}
        </Typography>
        <Stack
          direction="row"
          sx={{ justifyContent: "space-between", alignItems: "center", gap: 2, mt: 0.5 }}
        >
          <Typography sx={{ fontVariantNumeric: "tabular-nums" }}>
            {t("presence.since", { time: since })}
          </Typography>
          <Button
            component={RouterLink}
            to={`/shifts/${item.shift.shiftId}`}
            state={{ back }}
            aria-label={t("presence.historyLabel", { name, time: since })}
          >
            {t("clock.history", { ns: "clock" })}
          </Button>
        </Stack>
      </CardContent>
    </Card>
  );
}
