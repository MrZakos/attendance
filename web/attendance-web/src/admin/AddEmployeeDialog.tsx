import { zodResolver } from "@hookform/resolvers/zod";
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
import type { components } from "../api/schema";
import { markRejectedFields } from "../app/rejectedFields";
import { useServices } from "../app/services";
import { z } from "../app/validation";
import { ActivationCodeDetails } from "../auth/ActivationCodeDetails";
import { ProblemAlert } from "../auth/ProblemAlert";
import { formatDateTime } from "../format/dateTime";
import { employeeFields, type Team } from "./employees";

type Added = components["schemas"]["EmployeeAddedResponse"];

const employeeForm = z.object({
  personnelNumber: employeeFields.personnelNumber,
  displayName: employeeFields.displayName,
  localName: z
    .string()
    .trim()
    .toLowerCase()
    .regex(/^[a-z0-9][a-z0-9._-]{0,63}$/),
  teamId: z.string(),
});

type EmployeeForm = z.infer<typeof employeeForm>;

type Attempt = Pick<EmployeeForm, "personnelNumber" | "localName">;

const fields = ["personnelNumber", "displayName", "localName", "teamId"] as const;

export function AddEmployeeDialog({
  teams,
  companyCode,
  zone,
  onListChanged,
  onTeamMissing,
  onDone,
  onClose,
}: {
  teams: readonly Team[];
  companyCode: string;
  zone: string;
  onListChanged: () => void;
  onTeamMissing: () => void;
  onDone: (name: string) => void;
  onClose: () => void;
}) {
  const { t, i18n } = useTranslation("admin");
  const { api } = useServices();
  const titleId = useId();
  const [added, setAdded] = useState<Added>();
  const [failure, setFailure] = useState<Failure>();
  const [unanswered, setUnanswered] = useState<readonly Attempt[]>([]);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<EmployeeForm>({
    resolver: zodResolver(employeeForm),
    defaultValues: { personnelNumber: "", displayName: "", localName: "", teamId: "" },
  });
  const personnelNumber = register("personnelNumber");
  const displayName = register("displayName");
  const localName = register("localName");
  const teamId = register("teamId");

  const maybeAdded = (field: keyof Attempt, value: string) =>
    unanswered.some((attempt) => attempt[field] === value);

  const noAnswer = (values: EmployeeForm, failed: Failure) => {
    setUnanswered((attempts) => [
      ...attempts,
      { personnelNumber: values.personnelNumber, localName: values.localName },
    ]);
    setFailure(failed);
    onListChanged();
  };

  const submit = handleSubmit(async (values) => {
    setFailure(undefined);
    try {
      const { data, error, response } = await api.POST("/api/v1/employees", {
        body: {
          personnelNumber: values.personnelNumber,
          displayName: values.displayName,
          localName: values.localName,
          teamId: values.teamId === "" ? null : values.teamId,
        },
      });
      if (data !== undefined) {
        setAdded(data);
        onListChanged();
        return;
      }

      const code = readProblem(error)?.code;
      if (response.status >= 500) {
        noAnswer(values, failureOf(response, error));
      } else if (code === "personnel-number-taken") {
        setError(
          "personnelNumber",
          { type: maybeAdded("personnelNumber", values.personnelNumber) ? "maybeAdded" : "taken" },
          { shouldFocus: true },
        );
      } else if (code === "sign-in-name-taken") {
        setError(
          "localName",
          { type: maybeAdded("localName", values.localName) ? "maybeAdded" : "taken" },
          { shouldFocus: true },
        );
      } else if (response.status === 404 && values.teamId !== "") {
        setError("teamId", { type: "server" }, { shouldFocus: true });
        onTeamMissing();
      } else if (!markRejectedFields(error, fields, setError)) {
        setFailure(failureOf(response, error));
      }
    } catch (error) {
      noAnswer(values, failureFromError(error));
    }
  });

  const personnelNumberHelp =
    errors.personnelNumber === undefined
      ? t("add.personnelNumberHint")
      : errors.personnelNumber.type === "maybeAdded"
        ? t("add.maybeAdded")
        : errors.personnelNumber.type === "taken"
          ? t("add.taken.personnelNumber")
          : t("add.invalid.personnelNumber");
  const localNameHelp =
    errors.localName === undefined
      ? `…@${companyCode}`
      : errors.localName.type === "maybeAdded"
        ? t("add.maybeAdded")
        : errors.localName.type === "taken"
          ? t("add.taken.localName")
          : t("add.invalid.localName");

  return (
    <Dialog
      open
      onClose={added === undefined && !isSubmitting ? onClose : undefined}
      aria-labelledby={titleId}
      fullWidth
      maxWidth="sm"
    >
      {added !== undefined ? (
        <ActivationCodeDetails
          titleId={titleId}
          title={t("add.codeTitle")}
          intro={t("add.codeIntro", {
            name: added.displayName,
            expires: formatDateTime(added.activationCodeExpiresAt, zone, i18n.language),
            zone,
          })}
          signInName={added.signInName}
          activationCode={added.activationCode}
          onDone={() => onDone(added.displayName)}
        />
      ) : (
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
          <DialogTitle id={titleId}>{t("add.title")}</DialogTitle>
          <DialogContent>
            <Stack spacing={2.5} sx={{ pt: 1 }}>
              {failure !== undefined && <ProblemAlert failure={failure} />}
              <TextField
                {...personnelNumber}
                inputRef={personnelNumber.ref}
                label={t("add.personnelNumber")}
                required
                autoCapitalize="none"
                spellCheck={false}
                error={errors.personnelNumber !== undefined}
                helperText={personnelNumberHelp}
              />
              <TextField
                {...displayName}
                inputRef={displayName.ref}
                label={t("add.displayName")}
                required
                error={errors.displayName !== undefined}
                helperText={
                  errors.displayName === undefined ? undefined : t("add.invalid.displayName")
                }
              />
              <TextField
                {...localName}
                inputRef={localName.ref}
                label={t("add.localName")}
                required
                autoCapitalize="none"
                autoComplete="off"
                spellCheck={false}
                error={errors.localName !== undefined}
                helperText={localNameHelp}
              />
              <TextField
                {...teamId}
                inputRef={teamId.ref}
                select
                label={t("add.team")}
                error={errors.teamId !== undefined}
                helperText={errors.teamId === undefined ? undefined : t("add.invalid.teamId")}
                slotProps={{ select: { native: true }, inputLabel: { shrink: true } }}
              >
                <option value="">{t("add.noTeam")}</option>
                {teams.map((team) => (
                  <option key={team.id} value={team.id}>
                    {team.name}
                  </option>
                ))}
              </TextField>
            </Stack>
          </DialogContent>
          <DialogActions>
            <Button onClick={onClose} disabled={isSubmitting}>
              {t("add.cancel")}
            </Button>
            <Button
              type="submit"
              variant="contained"
              aria-disabled={isSubmitting}
              sx={isSubmitting ? { opacity: 0.65 } : undefined}
            >
              {isSubmitting ? t("add.saving") : t("add.save")}
            </Button>
          </DialogActions>
        </Box>
      )}
    </Dialog>
  );
}
