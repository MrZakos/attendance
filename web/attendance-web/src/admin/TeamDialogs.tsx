import { zodResolver } from "@hookform/resolvers/zod";
import Alert from "@mui/material/Alert";
import Autocomplete from "@mui/material/Autocomplete";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Dialog from "@mui/material/Dialog";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import { useId, useState } from "react";
import { useForm } from "react-hook-form";
import { useTranslation } from "react-i18next";
import { failureFromError, failureOf, readProblem, type Failure } from "../api/problems";
import { versionTag } from "../api/versions";
import { markRejectedFields } from "../app/rejectedFields";
import { useServices } from "../app/services";
import { z } from "../app/validation";
import { ProblemAlert } from "../auth/ProblemAlert";
import { personName, type People, type Person } from "../team/people";
import { usePersonLabel } from "../team/TeamFilters";
import type { Team } from "./employees";

export const mostManagers = 20;

const nameForm = z.object({ name: z.string().trim().min(1).max(100) });

type NameForm = z.infer<typeof nameForm>;

export function TeamNameDialog({
  team,
  onDone,
  onStale,
  onClose,
}: {
  team: Team | undefined;
  onDone: (name: string, unchanged: boolean) => void;
  onStale: () => void;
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
  } = useForm<NameForm>({
    resolver: zodResolver(nameForm),
    defaultValues: { name: team?.name ?? "" },
  });
  const name = register("name");

  const submit = handleSubmit(async (values) => {
    setFailure(undefined);
    if (team !== undefined && values.name === team.name) {
      onDone(values.name, true);
      return;
    }

    try {
      const { data, error, response } =
        team === undefined
          ? await api.POST("/api/v1/teams", { body: { name: values.name } })
          : await api.PATCH("/api/v1/teams/{id}", {
              params: { path: { id: team.id }, header: { "If-Match": versionTag(team.version) } },
              body: { name: values.name },
            });
      if (data !== undefined) {
        onDone(data.name, false);
        return;
      }

      if (response.status === 412) {
        onStale();
        return;
      }

      if (readProblem(error)?.code === "team-name-taken") {
        setError("name", { type: "taken" }, { shouldFocus: true });
      } else if (!markRejectedFields(error, ["name"], setError)) {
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
        <DialogTitle id={titleId}>
          {team === undefined ? t("teams.addTitle") : t("teams.renameTitle", { name: team.name })}
        </DialogTitle>
        <DialogContent>
          <Stack spacing={2.5} sx={{ pt: 1 }}>
            {failure !== undefined && <ProblemAlert failure={failure} />}
            <TextField
              {...name}
              inputRef={name.ref}
              label={t("teams.name")}
              required
              error={errors.name !== undefined}
              helperText={
                errors.name === undefined
                  ? undefined
                  : errors.name.type === "taken"
                    ? t("teams.taken")
                    : t("teams.invalidName")
              }
            />
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose} disabled={isSubmitting}>
            {t("teams.cancel")}
          </Button>
          <Button
            type="submit"
            variant="contained"
            aria-disabled={isSubmitting}
            sx={isSubmitting ? { opacity: 0.65 } : undefined}
          >
            {isSubmitting ? t("teams.saving") : t("teams.save")}
          </Button>
        </DialogActions>
      </Box>
    </Dialog>
  );
}

export function ManagersDialog({
  team,
  people,
  onDone,
  onStale,
  onRefused,
  onClose,
}: {
  team: Team;
  people: People;
  onDone: (unchanged: boolean) => void;
  onStale: () => void;
  onRefused: () => void;
  onClose: () => void;
}) {
  const { t } = useTranslation("admin");
  const { t: teamT } = useTranslation("team");
  const personLabel = usePersonLabel();
  const { api } = useServices();
  const titleId = useId();
  const [chosen, setChosen] = useState<readonly string[]>(team.managers);
  const [busy, setBusy] = useState(false);
  const [failure, setFailure] = useState<Failure>();
  const [refused, setRefused] = useState(false);
  const known = new Map(people.people.map((person) => [person.employeeId, person]));
  const options = people.people
    .filter((person) => person.active || chosen.includes(person.employeeId))
    .toSorted((left, right) => personName(left).localeCompare(personName(right)));
  const selected = chosen.map(
    (id): Person =>
      known.get(id) ?? {
        employeeId: id,
        personnelNumber: "",
        displayName: null,
        teamId: null,
        active: false,
      },
  );
  const label = (person: Person) =>
    known.has(person.employeeId) ? personLabel(person) : t("teams.unknownPerson");

  const save = async () => {
    if (busy) {
      return;
    }

    const unchanged =
      chosen.length === team.managers.length && chosen.every((id) => team.managers.includes(id));
    if (unchanged) {
      onDone(true);
      return;
    }

    setBusy(true);
    setFailure(undefined);
    setRefused(false);
    try {
      const { data, error, response } = await api.PUT("/api/v1/teams/{id}/managers", {
        params: { path: { id: team.id }, header: { "If-Match": versionTag(team.version) } },
        body: { employeeIds: [...chosen] },
      });
      if (data !== undefined) {
        onDone(false);
        return;
      }

      if (response.status === 412) {
        onStale();
        return;
      }

      if (response.status === 404 || readProblem(error)?.code === "employee-inactive") {
        setRefused(true);
        onRefused();
        return;
      }

      setFailure(failureOf(response, error));
    } catch (error) {
      setFailure(failureFromError(error));
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog
      open
      onClose={busy ? undefined : onClose}
      aria-labelledby={titleId}
      fullWidth
      maxWidth="sm"
    >
      <DialogTitle id={titleId}>{t("teams.managersTitle", { name: team.name })}</DialogTitle>
      <DialogContent>
        <Stack spacing={2.5} sx={{ pt: 1 }}>
          {failure !== undefined && <ProblemAlert failure={failure} />}
          {refused && <Alert severity="warning">{t("teams.managerRefused")}</Alert>}
          <Autocomplete
            multiple
            options={options}
            value={selected}
            onChange={(_, value) => setChosen(value.map((person) => person.employeeId))}
            getOptionLabel={label}
            isOptionEqualToValue={(option, value) => option.employeeId === value.employeeId}
            getOptionDisabled={(person) =>
              chosen.length >= mostManagers && !chosen.includes(person.employeeId)
            }
            filterSelectedOptions
            noOptionsText={t("teams.noPeople")}
            openText={teamT("edit.openPeople")}
            closeText={teamT("edit.closePeople")}
            clearText={t("teams.clearManagers")}
            renderInput={(params) => (
              <TextField
                {...params}
                label={t("teams.managers")}
                helperText={t("teams.managersLimit", { count: mostManagers })}
              />
            )}
          />
          <Alert severity="info">{t("teams.managersHint")}</Alert>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={busy}>
          {t("teams.cancel")}
        </Button>
        <Button
          variant="contained"
          aria-disabled={busy}
          sx={busy ? { opacity: 0.65 } : undefined}
          onClick={() => void save()}
        >
          {busy ? t("teams.saving") : t("teams.save")}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
