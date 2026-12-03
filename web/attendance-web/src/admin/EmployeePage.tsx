import { zodResolver } from "@hookform/resolvers/zod";
import ArrowBack from "@mui/icons-material/ArrowBack";
import DownloadOutlined from "@mui/icons-material/DownloadOutlined";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Container from "@mui/material/Container";
import Dialog from "@mui/material/Dialog";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useId, useState, type ReactNode } from "react";
import { useForm } from "react-hook-form";
import { useTranslation } from "react-i18next";
import { Link as RouterLink, useLocation, useParams } from "react-router";
import { failureFromError, failureOf, readProblem, type Failure } from "../api/problems";
import type { components } from "../api/schema";
import { versionTag } from "../api/versions";
import { markRejectedFields } from "../app/rejectedFields";
import { attachmentNameOf, saveFile } from "../app/saveFile";
import { useServices } from "../app/services";
import { z } from "../app/validation";
import { ActivationCodeDetails } from "../auth/ActivationCodeDetails";
import { ProblemAlert } from "../auth/ProblemAlert";
import { useReauthenticate } from "../auth/reauthentication";
import { displayTimeZone, platformTimeZone, useSession } from "../auth/session";
import { withReauthentication } from "../auth/withReauthentication";
import { formatDateTime } from "../format/dateTime";
import { ConfirmDialog } from "../layout/ConfirmDialog";
import { LoadFailure, Loading } from "../layout/LoadState";
import { Notice } from "../layout/Notice";
import { AdminTabs } from "./AdminTabs";
import { EmployeeMarks } from "./EmployeeMarks";
import {
  employeeFields,
  employeeQuery,
  employeesQueryKey,
  statesDisagree,
  teamsQuery,
  type Employee,
  type Team,
} from "./employees";

type IssuedCode = components["schemas"]["ActivationCodeResponse"];

type Confirming = "deactivate" | "reactivate" | "password" | "secondStep";

const editForm = z.object({
  displayName: employeeFields.displayName,
  teamId: z.string(),
});

type EditForm = z.infer<typeof editForm>;

function backOf(state: unknown): string {
  if (typeof state === "object" && state !== null && "back" in state) {
    const { back } = state;
    if (typeof back === "string" && /^\/admin\/(?:employees|audit)(?:\?|$)/.test(back)) {
      return back;
    }
  }

  return "/admin/employees";
}

type Said =
  | "saved"
  | "unchanged"
  | "stale"
  | "saveAgain"
  | "inactive"
  | "deactivated"
  | "reactivated"
  | "secondStepReset";

export function EmployeePage() {
  const { t } = useTranslation("admin");
  const { id = "" } = useParams();
  const { state } = useLocation();
  const { api } = useServices();
  const queryClient = useQueryClient();
  const { data: session } = useSession();
  const employee = useQuery(employeeQuery(api, id));
  const teams = useQuery(teamsQuery(api));
  const [notice, setNotice] = useState<Said>();
  const [said, setSaid] = useState(0);
  const zone = session === undefined ? platformTimeZone : displayTimeZone(session);
  const failure = employee.error ?? teams.error;

  const listChanged = () =>
    void queryClient.invalidateQueries({
      queryKey: employeesQueryKey,
      predicate: (query) => query.queryKey[2] === "list",
    });

  const changed = (next: Employee) => {
    queryClient.setQueryData(employeeQuery(api, id).queryKey, next);
    listChanged();
  };

  const reload = () => {
    void employee.refetch();
    listChanged();
  };

  const say = (next: Said) => {
    setNotice(next);
    setSaid((count) => count + 1);
  };

  return (
    <Container maxWidth="md" sx={{ py: 3 }}>
      <Stack spacing={2.5}>
        <AdminTabs />
        <Box>
          <Button component={RouterLink} to={backOf(state)} startIcon={<ArrowBack />}>
            {backOf(state).startsWith("/admin/audit")
              ? t("employee.backToAudit")
              : t("employee.back")}
          </Button>
        </Box>
        {employee.data === undefined || teams.data === undefined ? (
          failure === null ? (
            <Loading />
          ) : (
            <LoadFailure
              failure={failureFromError(failure)}
              onRetry={() => void (employee.error === null ? teams.refetch() : employee.refetch())}
            />
          )
        ) : (
          <>
            <Stack spacing={0.5}>
              <Typography variant="h4" component="h1" sx={{ overflowWrap: "anywhere" }}>
                {employee.data.displayName}
              </Typography>
              <EmployeeMarks employee={employee.data} />
            </Stack>
            <Notice
              key={said}
              message={
                notice === undefined
                  ? undefined
                  : notice === "inactive"
                    ? t("inactive")
                    : t(`employee.${notice}`, { name: employee.data.displayName })
              }
              severity={
                notice === "stale" || notice === "saveAgain" || notice === "inactive"
                  ? "warning"
                  : "success"
              }
              onClose={() => setNotice(undefined)}
            />
            <Details employee={employee.data} />
            <EditCard
              key={`${employee.data.displayName}|${employee.data.teamId ?? ""}`}
              employee={employee.data}
              teams={teams.data}
              onSaved={(next, unchanged) => {
                if (next !== undefined) {
                  changed(next);
                }

                say(unchanged ? "unchanged" : "saved");
              }}
              onStale={(current) => {
                const kept =
                  current.displayName === employee.data.displayName &&
                  current.teamId === employee.data.teamId;
                changed(current);
                say(kept ? "saveAgain" : "stale");
              }}
              onTeamMissing={() => void teams.refetch()}
            />
            <AccessCard
              employee={employee.data}
              zone={zone}
              onChanged={changed}
              onReload={reload}
              onNotice={say}
            />
            <ExportCard employee={employee.data} />
          </>
        )}
      </Stack>
    </Container>
  );
}

function Fact({ term, children }: { term: string; children: ReactNode }) {
  return (
    <>
      <Typography component="dt" color="text.secondary">
        {term}
      </Typography>
      <Typography component="dd" sx={{ m: 0, mb: { xs: 1.5, sm: 0 }, overflowWrap: "anywhere" }}>
        {children}
      </Typography>
    </>
  );
}

function Details({ employee }: { employee: Employee }) {
  const { t } = useTranslation("admin");
  const active = employee.status === "Active";

  return (
    <Card variant="outlined">
      <CardContent>
        <Stack spacing={2}>
          <Typography variant="h6" component="h2">
            {t("employee.details")}
          </Typography>
          {statesDisagree(employee) && (
            <Alert severity="warning">
              {t("employee.mismatch", {
                record: active ? t("employee.recordActive") : t("employee.recordInactive"),
                account: employee.accountActive
                  ? t("employee.accountOn")
                  : t("employee.accountOff"),
              })}
            </Alert>
          )}
          <Box
            component="dl"
            sx={{
              display: "grid",
              gridTemplateColumns: { xs: "1fr", sm: "max-content 1fr" },
              columnGap: 3,
              rowGap: { xs: 0.5, sm: 1.5 },
              m: 0,
            }}
          >
            <Fact term={t("employee.personnelNumber")}>{employee.personnelNumber}</Fact>
            <Fact term={t("employee.signInName")}>{employee.signInName}</Fact>
            <Fact term={t("employee.status")}>
              {active ? t("employee.active") : t("employee.inactive")}
            </Fact>
            <Fact term={t("employee.account")}>
              {[
                employee.accountActive
                  ? t("employee.accountActive")
                  : t("employee.accountInactive"),
                ...(employee.activated ? [] : [t("employee.pending")]),
              ].join(" · ")}
            </Fact>
          </Box>
        </Stack>
      </CardContent>
    </Card>
  );
}

function EditCard({
  employee,
  teams,
  onSaved,
  onStale,
  onTeamMissing,
}: {
  employee: Employee;
  teams: readonly Team[];
  onSaved: (next: Employee | undefined, unchanged: boolean) => void;
  onStale: (current: Employee) => void;
  onTeamMissing: () => void;
}) {
  const { t } = useTranslation("admin");
  const { api } = useServices();
  const [failure, setFailure] = useState<Failure>();
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<EditForm>({
    resolver: zodResolver(editForm),
    defaultValues: { displayName: employee.displayName, teamId: employee.teamId ?? "" },
  });
  const displayName = register("displayName");
  const teamId = register("teamId");
  const shownTeams = teams.some((team) => team.id === employee.teamId)
    ? teams
    : [
        ...teams,
        ...(employee.teamId === null
          ? []
          : [{ id: employee.teamId, name: t("employee.currentTeam") }]),
      ];

  const save = (body: { displayName: string; teamId: string | null }, version: string) =>
    api.PUT("/api/v1/employees/{id}", {
      params: { path: { id: employee.id }, header: { "If-Match": versionTag(version) } },
      body,
    });

  const read = async () => {
    const { data } = await api.GET("/api/v1/employees/{id}", {
      params: { path: { id: employee.id } },
    });
    return data;
  };

  const submit = handleSubmit(async (values) => {
    setFailure(undefined);
    const body = {
      displayName: values.displayName,
      teamId: values.teamId === "" ? null : values.teamId,
    };
    if (body.displayName === employee.displayName && body.teamId === employee.teamId) {
      onSaved(undefined, true);
      return;
    }

    try {
      let answer = await save(body, employee.version);
      let current: Employee | undefined;
      if (answer.response.status === 412) {
        current = await read();
        if (
          current !== undefined &&
          current.displayName === employee.displayName &&
          current.teamId === employee.teamId
        ) {
          answer = await save(body, current.version);
          current = answer.response.status === 412 ? await read() : current;
        }
      }

      const { data, error, response } = answer;
      if (data !== undefined) {
        onSaved(data, false);
        return;
      }

      if (response.status === 412 && current !== undefined) {
        onStale(current);
        return;
      }

      if (response.status === 404 && body.teamId !== null && body.teamId !== employee.teamId) {
        setError("teamId", { type: "server" }, { shouldFocus: true });
        onTeamMissing();
        return;
      }

      if (!markRejectedFields(error, ["displayName", "teamId"], setError)) {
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
          <Stack spacing={2.5}>
            <Typography variant="h6" component="h2">
              {t("employee.edit")}
            </Typography>
            {failure !== undefined && <ProblemAlert failure={failure} />}
            <TextField
              {...displayName}
              inputRef={displayName.ref}
              label={t("employee.displayName")}
              required
              error={errors.displayName !== undefined}
              helperText={
                errors.displayName === undefined ? undefined : t("employee.invalid.displayName")
              }
            />
            <TextField
              {...teamId}
              inputRef={teamId.ref}
              select
              label={t("employee.team")}
              error={errors.teamId !== undefined}
              helperText={errors.teamId === undefined ? undefined : t("employee.invalid.teamId")}
              slotProps={{ select: { native: true }, inputLabel: { shrink: true } }}
            >
              <option value="">{t("employee.noTeam")}</option>
              {shownTeams.map((team) => (
                <option key={team.id} value={team.id}>
                  {team.name}
                </option>
              ))}
            </TextField>
            <Box>
              <Button
                type="submit"
                variant="contained"
                aria-disabled={isSubmitting}
                sx={isSubmitting ? { opacity: 0.65 } : undefined}
              >
                {isSubmitting ? t("employee.saving") : t("employee.save")}
              </Button>
            </Box>
          </Stack>
        </Box>
      </CardContent>
    </Card>
  );
}

function AccessCard({
  employee,
  zone,
  onChanged,
  onReload,
  onNotice,
}: {
  employee: Employee;
  zone: string;
  onChanged: (next: Employee) => void;
  onReload: () => void;
  onNotice: (said: Said) => void;
}) {
  const { t, i18n } = useTranslation("admin");
  const { api } = useServices();
  const reauthenticate = useReauthenticate();
  const codeTitleId = useId();
  const [confirming, setConfirming] = useState<Confirming>();
  const [code, setCode] = useState<IssuedCode>();
  const name = employee.displayName;
  const usable = employee.status === "Active" && employee.accountActive;
  const halfDone = statesDisagree(employee);
  const path = { params: { path: { id: employee.id } } };

  const refusedAsInactive = (error: unknown): boolean => {
    if (readProblem(error)?.code !== "employee-inactive") {
      return false;
    }

    setConfirming(undefined);
    onNotice("inactive");
    onReload();
    return true;
  };

  const changeStatus = async (
    change: "deactivate" | "reactivate",
  ): Promise<Failure | undefined> => {
    const { data, error, response } =
      change === "deactivate"
        ? await api.POST("/api/v1/employees/{id}/deactivate", path)
        : await api.POST("/api/v1/employees/{id}/reactivate", path);
    if (data === undefined) {
      return failureOf(response, error);
    }

    setConfirming(undefined);
    onChanged(data);
    onNotice(change === "deactivate" ? "deactivated" : "reactivated");
    return undefined;
  };

  const resetPassword = async (): Promise<Failure | undefined> => {
    const { data, error, response } = await withReauthentication(reauthenticate, () =>
      api.POST("/api/v1/employees/{id}/activation-code", path),
    );
    if (data === undefined) {
      return refusedAsInactive(error) ? undefined : failureOf(response, error);
    }

    setConfirming(undefined);
    setCode(data);
    onReload();
    return undefined;
  };

  const resetSecondStep = async (): Promise<Failure | undefined> => {
    const { data, error, response } = await withReauthentication(reauthenticate, () =>
      api.POST("/api/v1/employees/{id}/second-factor/reset", path),
    );
    if (data === undefined) {
      return refusedAsInactive(error) ? undefined : failureOf(response, error);
    }

    setConfirming(undefined);
    onChanged(data);
    onNotice("secondStepReset");
    return undefined;
  };

  return (
    <Card variant="outlined">
      <CardContent>
        <Stack spacing={2}>
          <Typography variant="h6" component="h2">
            {t("employee.access")}
          </Typography>
          <Stack
            direction={{ xs: "column", sm: "row" }}
            useFlexGap
            sx={{ gap: 1.5, alignItems: { xs: "stretch", sm: "flex-start" } }}
          >
            {(usable || halfDone) && (
              <Button variant="outlined" color="error" onClick={() => setConfirming("deactivate")}>
                {t("employee.deactivate")}
              </Button>
            )}
            {!usable && (
              <Button variant="outlined" onClick={() => setConfirming("reactivate")}>
                {t("employee.reactivate")}
              </Button>
            )}
          </Stack>
          <Typography variant="body2" color="text.secondary">
            {usable ? t("employee.resetOrder") : t("employee.inactiveNoResets")}
          </Typography>
          <Stack direction={{ xs: "column", sm: "row" }} useFlexGap sx={{ gap: 1.5 }}>
            <Button variant="outlined" disabled={!usable} onClick={() => setConfirming("password")}>
              {t("employee.resetPassword")}
            </Button>
            <Button
              variant="outlined"
              disabled={!usable}
              onClick={() => setConfirming("secondStep")}
            >
              {t("employee.resetSecondStep")}
            </Button>
          </Stack>
        </Stack>
      </CardContent>
      {confirming === "deactivate" && (
        <ConfirmDialog
          title={t("employee.deactivateTitle", { name })}
          body={t("employee.deactivateBody", { name })}
          confirm={t("employee.confirmDeactivate")}
          danger
          onConfirm={() => changeStatus("deactivate")}
          onClose={() => setConfirming(undefined)}
        />
      )}
      {confirming === "reactivate" && (
        <ConfirmDialog
          title={t("employee.reactivateTitle", { name })}
          body={t("employee.reactivateBody", { name })}
          confirm={t("employee.confirmReactivate")}
          danger={false}
          onConfirm={() => changeStatus("reactivate")}
          onClose={() => setConfirming(undefined)}
        />
      )}
      {confirming === "password" && (
        <ConfirmDialog
          title={t("employee.resetPasswordTitle", { name })}
          body={t("employee.resetPasswordBody")}
          confirm={t("employee.confirmReset")}
          busyLabel={t("employee.resetting")}
          danger
          onConfirm={resetPassword}
          onClose={() => setConfirming(undefined)}
        />
      )}
      {confirming === "secondStep" && (
        <ConfirmDialog
          title={t("employee.resetSecondStepTitle", { name })}
          body={t("employee.resetSecondStepBody")}
          confirm={t("employee.confirmReset")}
          busyLabel={t("employee.resetting")}
          danger
          onConfirm={resetSecondStep}
          onClose={() => setConfirming(undefined)}
        />
      )}
      {code !== undefined && (
        <Dialog open aria-labelledby={codeTitleId} fullWidth maxWidth="sm">
          <ActivationCodeDetails
            titleId={codeTitleId}
            title={t("employee.codeTitle")}
            intro={t("employee.codeIntro", {
              name,
              expires: formatDateTime(code.activationCodeExpiresAt, zone, i18n.language),
              zone,
            })}
            signInName={code.signInName}
            activationCode={code.activationCode}
            onDone={() => setCode(undefined)}
          />
        </Dialog>
      )}
    </Card>
  );
}

function ExportCard({ employee }: { employee: Employee }) {
  const { t } = useTranslation("admin");
  const { api } = useServices();
  const [busy, setBusy] = useState(false);
  const [failure, setFailure] = useState<Failure>();

  const download = async () => {
    if (busy) {
      return;
    }

    setBusy(true);
    setFailure(undefined);
    try {
      const { data, error, response } = await api.GET("/api/v1/employees/{id}/data-export", {
        params: { path: { id: employee.id } },
        parseAs: "blob",
      });
      if (data === undefined) {
        setFailure(failureOf(response, error));
        return;
      }

      saveFile(data, attachmentNameOf(response, `employee-${employee.personnelNumber}.json`));
    } catch (error) {
      setFailure(failureFromError(error));
    } finally {
      setBusy(false);
    }
  };

  return (
    <Card variant="outlined">
      <CardContent>
        <Stack spacing={2}>
          <Typography variant="h6" component="h2">
            {t("employee.export")}
          </Typography>
          {failure !== undefined && <ProblemAlert failure={failure} />}
          <Typography>{t("employee.exportBody")}</Typography>
          <Box>
            <Button
              variant="outlined"
              startIcon={<DownloadOutlined />}
              aria-disabled={busy}
              sx={busy ? { opacity: 0.65 } : undefined}
              onClick={() => void download()}
            >
              {busy ? t("employee.downloading") : t("employee.download")}
            </Button>
          </Box>
        </Stack>
      </CardContent>
    </Card>
  );
}
