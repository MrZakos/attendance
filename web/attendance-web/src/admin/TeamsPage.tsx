import GroupAddOutlined from "@mui/icons-material/GroupAddOutlined";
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
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { failureFromError } from "../api/problems";
import { useServices } from "../app/services";
import { LoadFailure, Loading } from "../layout/LoadState";
import { Notice } from "../layout/Notice";
import { peopleQuery, personName, teamQueryKey } from "../team/people";
import { AdminTabs } from "./AdminTabs";
import { adminQueryKey, teamsQuery, type Team } from "./employees";
import { ManagersDialog, TeamNameDialog } from "./TeamDialogs";

type Open = { kind: "add" } | { kind: "rename"; team: Team } | { kind: "managers"; team: Team };

export function TeamsPage() {
  const { t } = useTranslation("admin");
  const { api } = useServices();
  const queryClient = useQueryClient();
  const teams = useQuery(teamsQuery(api));
  const people = useQuery(peopleQuery(api));
  const [open, setOpen] = useState<Open>();
  const [notice, setNotice] = useState<{ text: string; warning: boolean }>();
  const [said, setSaid] = useState(0);
  const failure = teams.error ?? people.error;

  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: [...adminQueryKey, "teams"] });
    void queryClient.invalidateQueries({ queryKey: teamQueryKey });
  };

  const finish = (text: string, warning = false) => {
    setOpen(undefined);
    refresh();
    setNotice({ text, warning });
    setSaid((count) => count + 1);
  };

  const stale = () => finish(t("teams.stale"), true);

  return (
    <Container maxWidth="lg" sx={{ py: 3 }}>
      <Stack spacing={2.5}>
        <AdminTabs />
        <Stack
          direction="row"
          useFlexGap
          sx={{ gap: 1.5, flexWrap: "wrap", alignItems: "center", justifyContent: "space-between" }}
        >
          <Typography variant="h4" component="h1">
            {t("teams.title")}
          </Typography>
          <Button
            variant="contained"
            startIcon={<GroupAddOutlined />}
            onClick={() => {
              setNotice(undefined);
              setOpen({ kind: "add" });
            }}
          >
            {t("teams.add")}
          </Button>
        </Stack>
        <Notice
          key={said}
          message={notice?.text}
          severity={notice?.warning === true ? "warning" : "success"}
          onClose={() => setNotice(undefined)}
        />
        {teams.data === undefined || people.data === undefined ? (
          failure === null ? (
            <Loading />
          ) : (
            <LoadFailure
              failure={failureFromError(failure)}
              onRetry={() => void (teams.error === null ? people.refetch() : teams.refetch())}
            />
          )
        ) : teams.data.length === 0 ? (
          <Typography color="text.secondary">{t("teams.none")}</Typography>
        ) : (
          <TeamList
            teams={teams.data}
            names={
              new Map(people.data.people.map((person) => [person.employeeId, personName(person)]))
            }
            onRename={(team) => {
              setNotice(undefined);
              setOpen({ kind: "rename", team });
            }}
            onManagers={(team) => {
              setNotice(undefined);
              setOpen({ kind: "managers", team });
            }}
          />
        )}
      </Stack>
      {(open?.kind === "add" || open?.kind === "rename") && (
        <TeamNameDialog
          team={open.kind === "rename" ? open.team : undefined}
          onDone={(name, unchanged) =>
            finish(
              unchanged
                ? t("teams.unchanged")
                : open.kind === "add"
                  ? t("teams.added", { name })
                  : t("teams.renamed", { name }),
            )
          }
          onStale={stale}
          onClose={() => setOpen(undefined)}
        />
      )}
      {open?.kind === "managers" && people.data !== undefined && (
        <ManagersDialog
          team={open.team}
          people={people.data}
          onDone={(unchanged) =>
            finish(
              unchanged ? t("teams.unchanged") : t("teams.managersSaved", { name: open.team.name }),
            )
          }
          onStale={stale}
          onRefused={refresh}
          onClose={() => setOpen(undefined)}
        />
      )}
    </Container>
  );
}

function TeamList({
  teams,
  names,
  onRename,
  onManagers,
}: {
  teams: readonly Team[];
  names: ReadonlyMap<string, string>;
  onRename: (team: Team) => void;
  onManagers: (team: Team) => void;
}) {
  const { t } = useTranslation("admin");
  const wide = useMediaQuery((theme: Theme) => theme.breakpoints.up("md"), { noSsr: true });
  const managersOf = (team: Team) =>
    team.managers.length === 0
      ? t("teams.noManagers")
      : team.managers
          .map((id) => names.get(id) ?? t("teams.unknownPerson"))
          .toSorted((left, right) => left.localeCompare(right))
          .join(", ");
  const actions = (team: Team) => (
    <Stack direction="row" useFlexGap sx={{ gap: 1, flexWrap: "wrap" }}>
      <Button
        variant="outlined"
        aria-label={`${t("teams.rename")}: ${team.name}`}
        onClick={() => onRename(team)}
      >
        {t("teams.rename")}
      </Button>
      <Button
        variant="outlined"
        aria-label={`${t("teams.chooseManagers")}: ${team.name}`}
        onClick={() => onManagers(team)}
      >
        {t("teams.chooseManagers")}
      </Button>
    </Stack>
  );

  if (!wide) {
    return (
      <Stack spacing={1.5}>
        {teams.map((team) => (
          <Card key={team.id} variant="outlined">
            <CardContent>
              <Stack spacing={1}>
                <Typography variant="h6" component="h2" sx={{ overflowWrap: "anywhere" }}>
                  {team.name}
                </Typography>
                <Typography color="text.secondary">
                  {`${t("teams.managers")}: ${managersOf(team)}`}
                </Typography>
                {actions(team)}
              </Stack>
            </CardContent>
          </Card>
        ))}
      </Stack>
    );
  }

  return (
    <TableContainer component={Paper} variant="outlined">
      <Table aria-label={t("teams.title")}>
        <TableHead>
          <TableRow>
            <TableCell>{t("teams.team")}</TableCell>
            <TableCell>{t("teams.managers")}</TableCell>
            <TableCell>{t("teams.actions")}</TableCell>
          </TableRow>
        </TableHead>
        <TableBody>
          {teams.map((team) => (
            <TableRow key={team.id}>
              <TableCell sx={{ overflowWrap: "anywhere", fontWeight: 500 }}>{team.name}</TableCell>
              <TableCell>{managersOf(team)}</TableCell>
              <TableCell>{actions(team)}</TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </TableContainer>
  );
}
