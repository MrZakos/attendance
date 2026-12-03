import PersonAddAlt1Outlined from "@mui/icons-material/PersonAddAlt1Outlined";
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
import { useInfiniteQuery, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Link as RouterLink, useSearchParams } from "react-router";
import { FailureError, failureFromError, failureOf } from "../api/problems";
import { useServices } from "../app/services";
import { displayTimeZone, platformTimeZone, useSession } from "../auth/session";
import { LoadFailure, Loading } from "../layout/LoadState";
import { LoadMore } from "../layout/LoadMore";
import { Notice } from "../layout/Notice";
import { useFirstNewFocus } from "../layout/useFirstNewFocus";
import { TeamFilter } from "../team/TeamFilters";
import { AddEmployeeDialog } from "./AddEmployeeDialog";
import { AdminTabs } from "./AdminTabs";
import { EmployeeMarks } from "./EmployeeMarks";
import {
  companyCodeOf,
  employeesQueryKey,
  isEmployeeStatus,
  teamNames,
  teamsQuery,
  type Employee,
  type EmployeeStatus,
} from "./employees";

export function EmployeesPage() {
  const { t } = useTranslation("admin");
  const { api } = useServices();
  const queryClient = useQueryClient();
  const { data: session } = useSession();
  const [params, setParams] = useSearchParams();
  const [adding, setAdding] = useState(false);
  const [added, setAdded] = useState<string>();
  const firstNew = useFirstNewFocus();
  const teams = useQuery(teamsQuery(api));
  const requestedStatus = params.get("status");
  const status = isEmployeeStatus(requestedStatus) ? requestedStatus : undefined;
  const requestedTeam = params.get("team");
  const team = teams.data?.some((entry) => entry.id === requestedTeam)
    ? (requestedTeam ?? undefined)
    : undefined;
  const employees = useInfiniteQuery({
    queryKey: [...employeesQueryKey, "list", team, status],
    initialPageParam: undefined as string | undefined,
    queryFn: async ({ pageParam }) => {
      const { data, error, response } = await api.GET("/api/v1/employees", {
        params: {
          query: {
            ...(team === undefined ? {} : { teamId: team }),
            ...(status === undefined ? {} : { status }),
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
    enabled: teams.data !== undefined,
  });
  const items = employees.data?.pages.flatMap((page) => page.items) ?? [];
  const failure = teams.error ?? employees.error;
  const zone = session === undefined ? platformTimeZone : displayTimeZone(session);
  const back = `/admin/employees${params.size > 0 ? `?${params.toString()}` : ""}`;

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
    const result = await employees.fetchNextPage();
    const loaded = result.data?.pages.flatMap((page) => page.items) ?? [];
    firstNew.focusOnce(loaded[shown]?.id);
  };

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
            {t("employees.title")}
          </Typography>
          <Button
            variant="contained"
            startIcon={<PersonAddAlt1Outlined />}
            disabled={teams.data === undefined}
            onClick={() => {
              setAdded(undefined);
              setAdding(true);
            }}
          >
            {t("employees.add")}
          </Button>
        </Stack>
        {teams.data !== undefined && (
          <Stack direction={{ xs: "column", sm: "row" }} useFlexGap sx={{ gap: 1.5 }}>
            {teams.data.length > 0 && (
              <TeamFilter
                teams={teams.data}
                value={team}
                onChange={(chosen) => update({ team: chosen })}
              />
            )}
            <StatusFilter value={status} onChange={(chosen) => update({ status: chosen })} />
          </Stack>
        )}
        <Notice
          message={added === undefined ? undefined : t("employees.added", { name: added })}
          onClose={() => setAdded(undefined)}
        />
        {employees.data === undefined ? (
          failure === null ? (
            <Loading />
          ) : (
            <LoadFailure
              failure={failureFromError(failure)}
              onRetry={() => void (teams.error === null ? employees.refetch() : teams.refetch())}
            />
          )
        ) : items.length === 0 ? (
          <Typography color="text.secondary">{t("employees.none")}</Typography>
        ) : (
          <>
            <EmployeeList
              items={items}
              teams={teamNames(teams.data)}
              back={back}
              focusEmployee={firstNew.target}
              focusRef={firstNew.focusRef}
            />
            <LoadMore
              label={t("employees.more")}
              pages={employees}
              onLoad={() => void loadMore()}
            />
          </>
        )}
      </Stack>
      {adding && teams.data !== undefined && (
        <AddEmployeeDialog
          teams={teams.data}
          companyCode={companyCodeOf(session)}
          zone={zone}
          onListChanged={() => void queryClient.invalidateQueries({ queryKey: employeesQueryKey })}
          onTeamMissing={() => void teams.refetch()}
          onDone={(name) => {
            setAdding(false);
            setAdded(name);
          }}
          onClose={() => setAdding(false)}
        />
      )}
    </Container>
  );
}

function StatusFilter({
  value,
  onChange,
}: {
  value: EmployeeStatus | undefined;
  onChange: (status: EmployeeStatus | undefined) => void;
}) {
  const { t } = useTranslation("admin");
  return (
    <TextField
      select
      label={t("employees.status")}
      value={value ?? ""}
      onChange={(event) =>
        onChange(isEmployeeStatus(event.target.value) ? event.target.value : undefined)
      }
      slotProps={{ select: { native: true }, inputLabel: { shrink: true } }}
      sx={{ flex: 1, minWidth: 0 }}
    >
      <option value="">{t("employees.allStatuses")}</option>
      <option value="Active">{t("employees.active")}</option>
      <option value="Inactive">{t("employees.inactive")}</option>
    </TextField>
  );
}

type ListProps = {
  items: readonly Employee[];
  teams: ReadonlyMap<string, string>;
  back: string;
  focusEmployee: string | undefined;
  focusRef: (element: HTMLElement | null) => void;
};

function EmployeeLink({ employee, back }: { employee: Employee; back: string }) {
  return (
    <Link
      component={RouterLink}
      to={`/admin/employees/${employee.id}`}
      state={{ back }}
      sx={{ fontWeight: 500 }}
    >
      {employee.displayName}
    </Link>
  );
}

function EmployeeList({ items, teams, back, focusEmployee, focusRef }: ListProps) {
  const { t } = useTranslation("admin");
  const wide = useMediaQuery((theme: Theme) => theme.breakpoints.up("md"), { noSsr: true });
  const teamOf = (employee: Employee) =>
    (employee.teamId === null ? undefined : teams.get(employee.teamId)) ?? t("employees.noTeam");

  if (!wide) {
    return (
      <Stack spacing={1.5}>
        {items.map((employee) => (
          <Card
            key={employee.id}
            variant="outlined"
            ref={employee.id === focusEmployee ? focusRef : undefined}
            tabIndex={employee.id === focusEmployee ? -1 : undefined}
          >
            <CardContent>
              <Stack spacing={0.75}>
                <Typography variant="h6" component="h2">
                  <EmployeeLink employee={employee} back={back} />
                </Typography>
                <Typography color="text.secondary">
                  {`${employee.personnelNumber} · ${teamOf(employee)}`}
                </Typography>
                <Typography sx={{ overflowWrap: "anywhere" }}>{employee.signInName}</Typography>
                <EmployeeMarks employee={employee} />
              </Stack>
            </CardContent>
          </Card>
        ))}
      </Stack>
    );
  }

  return (
    <TableContainer component={Paper} variant="outlined">
      <Table aria-label={t("employees.title")}>
        <TableHead>
          <TableRow>
            <TableCell>{t("employees.person")}</TableCell>
            <TableCell>{t("employees.signInName")}</TableCell>
            <TableCell>{t("employees.team")}</TableCell>
            <TableCell>{t("employees.marks")}</TableCell>
          </TableRow>
        </TableHead>
        <TableBody>
          {items.map((employee) => (
            <TableRow
              key={employee.id}
              ref={employee.id === focusEmployee ? focusRef : undefined}
              tabIndex={employee.id === focusEmployee ? -1 : undefined}
            >
              <TableCell>
                <EmployeeLink employee={employee} back={back} />
                <Typography variant="body2" color="text.secondary">
                  {employee.personnelNumber}
                </Typography>
              </TableCell>
              <TableCell sx={{ overflowWrap: "anywhere" }}>{employee.signInName}</TableCell>
              <TableCell>{teamOf(employee)}</TableCell>
              <TableCell>
                <EmployeeMarks employee={employee} />
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </TableContainer>
  );
}
