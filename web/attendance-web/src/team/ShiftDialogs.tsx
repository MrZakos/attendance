import { zodResolver } from "@hookform/resolvers/zod";
import Alert from "@mui/material/Alert";
import Autocomplete from "@mui/material/Autocomplete";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Dialog from "@mui/material/Dialog";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import FormControl from "@mui/material/FormControl";
import FormControlLabel from "@mui/material/FormControlLabel";
import FormLabel from "@mui/material/FormLabel";
import Radio from "@mui/material/Radio";
import RadioGroup from "@mui/material/RadioGroup";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import { useId, useState, type ReactNode } from "react";
import {
  Controller,
  useForm,
  useWatch,
  type ErrorOption,
  type FieldError,
  type UseFormRegisterReturn,
} from "react-hook-form";
import { useTranslation } from "react-i18next";
import { failureFromError, failureOf, knownCode, type Failure } from "../api/problems";
import { useServices } from "../app/services";
import { z } from "../app/validation";
import { ProblemAlert } from "../auth/ProblemAlert";
import type { Shift } from "../clock/clocking";
import { useShiftTimes } from "../clock/ShiftParts";
import { formatCalendarDate } from "../format/calendar";
import { formatWallTime, wallTime } from "../format/dateTime";
import { personName, type People, type TeamShift } from "./people";
import { usePersonLabel } from "./TeamFilters";
import {
  addShift,
  correctShift,
  voidShift,
  type EditField,
  type EditOutcome,
  type ShiftCorrection,
} from "./shiftEdits";

type TimeName = "start" | "end";

type Twice = Partial<Record<TimeName, readonly string[]>>;

type Trouble = { failure: Failure; uncertain: boolean };

type Chosen = Partial<Record<TimeName, string>>;

const staleFailure: Failure = {
  kind: "problem",
  status: 412,
  code: "stale-version",
  retryAfterSeconds: undefined,
};

const voidedFailure: Failure = {
  kind: "problem",
  status: 409,
  code: "shift-voided",
  retryAfterSeconds: undefined,
};

const timeNames = ["start", "end"] as const;

function invalidFailure(code: string): Failure {
  return { kind: "problem", status: 400, code: knownCode(code), retryAfterSeconds: undefined };
}

const wall = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/;

const reason = z.string().trim().min(1).max(500);

const addForm = z.object({
  employeeId: z.string().min(1),
  start: z.string().regex(wall),
  end: z.string().regex(wall),
  reason,
});

const correctForm = z.object({
  start: z.string().regex(wall),
  end: z.union([z.literal(""), z.string().regex(wall)]),
  reason,
});

const voidForm = z.object({ reason });

type AddForm = z.infer<typeof addForm>;

type CorrectForm = z.infer<typeof correctForm>;

type VoidForm = z.infer<typeof voidForm>;

function wallTimes(shift: Shift, zone: string) {
  return {
    start: wallTime(shift.clockIn.utc, zone),
    end: shift.clockOut === null ? "" : wallTime(shift.clockOut.utc, zone),
  };
}

function withOffset(value: string, offset: string | undefined): string {
  return offset === undefined ? value : `${value}${offset}`;
}

function useFieldMessage() {
  const { t } = useTranslation("team");
  return (field: EditField, error: FieldError | undefined): string | undefined => {
    if (error === undefined) {
      return undefined;
    }

    const code = error.type === "server" ? knownCode(error.message) : undefined;
    return code === undefined || code === "invalid-request"
      ? t(`edit.invalid.${field}`)
      : t(`codes.${code}`, { ns: "problems" });
  };
}

function EditDialog({
  title,
  onClose,
  onSubmit,
  busy,
  submit,
  submitting,
  destructive = false,
  children,
}: {
  title: string;
  onClose: () => void;
  onSubmit: (incomplete: readonly string[]) => void;
  busy: boolean;
  submit: string;
  submitting: string;
  destructive?: boolean;
  children: ReactNode;
}) {
  const { t } = useTranslation("team");
  const titleId = useId();

  return (
    <Dialog open onClose={onClose} aria-labelledby={titleId} fullWidth maxWidth="sm">
      <Box
        component="form"
        noValidate
        onSubmit={(event) => {
          event.preventDefault();
          if (busy) {
            return;
          }

          const inputs = [...event.currentTarget.querySelectorAll("input")];
          onSubmit(inputs.filter((input) => input.validity.badInput).map((input) => input.name));
        }}
      >
        <DialogTitle id={titleId}>{title}</DialogTitle>
        <DialogContent>
          <Stack spacing={2.5} sx={{ pt: 1 }}>
            {children}
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose}>{t("edit.cancel")}</Button>
          <Button
            type="submit"
            variant="contained"
            color={destructive ? "error" : "primary"}
            aria-disabled={busy}
            sx={{ opacity: busy ? 0.65 : 1 }}
          >
            {busy ? submitting : submit}
          </Button>
        </DialogActions>
      </Box>
    </Dialog>
  );
}

function TroubleAlert({ trouble }: { trouble: Trouble | undefined }) {
  const { t } = useTranslation("team");
  if (trouble === undefined) {
    return null;
  }

  return (
    <ProblemAlert
      failure={trouble.failure}
      detail={trouble.uncertain ? t("edit.unsettled") : undefined}
    />
  );
}

function TimeField({
  label,
  registration,
  error,
  message,
  offsets,
  chosen,
  onChoose,
  value,
  required,
}: {
  label: string;
  registration: UseFormRegisterReturn;
  error: boolean;
  message: string | undefined;
  offsets: readonly string[] | undefined;
  chosen: string | undefined;
  onChoose: (offset: string) => void;
  value: string;
  required: boolean;
}) {
  const { t, i18n } = useTranslation("team");
  const choiceId = useId();
  const asked = offsets !== undefined && offsets.length === 2 && wall.test(value);

  return (
    <Stack spacing={1}>
      <TextField
        {...registration}
        inputRef={registration.ref}
        type="datetime-local"
        label={label}
        required={required}
        error={error}
        helperText={message}
        slotProps={{ inputLabel: { shrink: true } }}
      />
      {asked && (
        <FormControl>
          <FormLabel id={choiceId}>
            {t("edit.twice", { time: formatWallTime(value, i18n.language) })}
          </FormLabel>
          <RadioGroup
            aria-labelledby={choiceId}
            value={chosen ?? ""}
            onChange={(_, offset) => onChoose(offset)}
          >
            {offsets.map((offset, index) => (
              <FormControlLabel
                key={offset}
                value={offset}
                control={<Radio />}
                label={t(index === 0 ? "edit.first" : "edit.second", {
                  time: formatWallTime(value, i18n.language),
                  offset: `UTC${offset}`,
                })}
              />
            ))}
          </RadioGroup>
        </FormControl>
      )}
    </Stack>
  );
}

function useTimeChoices() {
  const [twice, setTwice] = useState<Twice>({});
  const [chosen, setChosen] = useState<Chosen>({});
  const ask = (field: TimeName, offsets: readonly string[]) => {
    setTwice((current) => ({ ...current, [field]: offsets }));
  };
  const forget = (field: TimeName) => {
    setTwice((current) => ({ ...current, [field]: undefined }));
    setChosen((current) => ({ ...current, [field]: undefined }));
  };
  return { twice, ask, chosen, setChosen, forget };
}

function reportUnfinished(
  incomplete: readonly string[],
  setError: (name: TimeName, error: ErrorOption, options: { shouldFocus: boolean }) => void,
): boolean {
  const unfinished = timeNames.filter((name) => incomplete.includes(name));
  for (const [index, name] of unfinished.entries()) {
    setError(name, { type: "incomplete" }, { shouldFocus: index === 0 });
  }

  return unfinished.length > 0;
}

function isTimeName(field: EditField): field is TimeName {
  return field === "start" || field === "end";
}

export function AddShiftDialog({
  people,
  person,
  zone,
  actor,
  onClose,
  onSaved,
  onUnsettled,
}: {
  people: People;
  person: string | undefined;
  zone: string;
  actor: string;
  onClose: () => void;
  onSaved: (shift: Shift) => void;
  onUnsettled: () => void;
}) {
  const { t } = useTranslation("team");
  const { api } = useServices();
  const message = useFieldMessage();
  const label = usePersonLabel();
  const [trouble, setTrouble] = useState<Trouble>();
  const { twice, ask, chosen, setChosen, forget } = useTimeChoices();
  const choices = people.people.filter((entry) => entry.active);
  const {
    register,
    control,
    handleSubmit,
    setError,
    clearErrors,
    formState: { errors, isSubmitting },
  } = useForm<AddForm>({
    resolver: zodResolver(addForm),
    defaultValues: {
      employeeId: choices.some((entry) => entry.employeeId === person) ? (person ?? "") : "",
      start: "",
      end: "",
      reason: "",
    },
  });
  const startValue = useWatch({ control, name: "start" });
  const endValue = useWatch({ control, name: "end" });
  const start = register("start", { onChange: () => forget("start") });
  const end = register("end", { onChange: () => forget("end") });
  const reasonField = register("reason");

  const submit = handleSubmit(async (values) => {
    setTrouble(undefined);
    const outcome = await addShift(api, actor, {
      employeeId: values.employeeId,
      start: withOffset(values.start, chosen.start),
      end: withOffset(values.end, chosen.end),
      reason: values.reason,
    });
    await settle(outcome, {
      onSaved,
      onUnsettled,
      onInvalid: (field, code, offsets) => {
        if (code === "offset-required" && isTimeName(field)) {
          ask(field, offsets);
        }

        setError(field, { type: "server", message: code }, { shouldFocus: true });
      },
      onStale: () => setTrouble({ failure: staleFailure, uncertain: false }),
      onFailed: setTrouble,
    });
  });

  return (
    <EditDialog
      title={t("edit.addTitle")}
      onClose={onClose}
      onSubmit={(incomplete) => {
        if (!reportUnfinished(incomplete, setError)) {
          void submit();
        }
      }}
      busy={isSubmitting}
      submit={t("edit.save")}
      submitting={t("edit.saving")}
    >
      <TroubleAlert trouble={trouble} />
      <Controller
        control={control}
        name="employeeId"
        render={({ field }) => (
          <Autocomplete
            options={choices}
            value={choices.find((entry) => entry.employeeId === field.value) ?? null}
            getOptionLabel={label}
            noOptionsText={t("edit.noPeople")}
            openText={t("edit.openPeople")}
            closeText={t("edit.closePeople")}
            clearText={t("edit.clearPerson")}
            isOptionEqualToValue={(option, chosenOption) =>
              option.employeeId === chosenOption.employeeId
            }
            onChange={(_, entry) => field.onChange(entry?.employeeId ?? "")}
            onBlur={field.onBlur}
            renderInput={(params) => (
              <TextField
                {...params}
                inputRef={field.ref}
                label={t("edit.person")}
                required
                error={errors.employeeId !== undefined}
                helperText={message("employeeId", errors.employeeId)}
              />
            )}
          />
        )}
      />
      <TimeField
        label={t("edit.start")}
        registration={start}
        error={errors.start !== undefined}
        message={message("start", errors.start)}
        offsets={twice.start}
        chosen={chosen.start}
        onChoose={(offset) => {
          setChosen((current) => ({ ...current, start: offset }));
          clearErrors("start");
        }}
        value={startValue}
        required
      />
      <TimeField
        label={t("edit.end")}
        registration={end}
        error={errors.end !== undefined}
        message={message("end", errors.end)}
        offsets={twice.end}
        chosen={chosen.end}
        onChoose={(offset) => {
          setChosen((current) => ({ ...current, end: offset }));
          clearErrors("end");
        }}
        value={endValue}
        required
      />
      <ReasonField registration={reasonField} error={errors.reason} message={message} />
      <Typography variant="body2" color="text.secondary">
        {t("zone", { zone })}
      </Typography>
    </EditDialog>
  );
}

function ReasonField({
  registration,
  error,
  message,
}: {
  registration: UseFormRegisterReturn;
  error: FieldError | undefined;
  message: (field: EditField, error: FieldError | undefined) => string | undefined;
}) {
  const { t } = useTranslation("team");
  return (
    <TextField
      {...registration}
      inputRef={registration.ref}
      label={t("edit.reason")}
      required
      error={error !== undefined}
      helperText={message("reason", error) ?? t("edit.reasonHint")}
      slotProps={{ htmlInput: { maxLength: 500 } }}
    />
  );
}

async function settle(
  outcome: EditOutcome,
  handlers: {
    onSaved: (shift: Shift) => void;
    onUnsettled: () => void;
    onInvalid: (field: EditField, code: string, offsets: readonly string[]) => void;
    onStale: () => void | Promise<void>;
    onFailed: (trouble: Trouble) => void;
  },
): Promise<void> {
  switch (outcome.kind) {
    case "saved":
      handlers.onSaved(outcome.shift);
      return;
    case "invalid":
      handlers.onInvalid(outcome.field, outcome.code, outcome.offsets);
      return;
    case "stale":
      await handlers.onStale();
      return;
    case "failed":
      if (outcome.uncertain) {
        handlers.onUnsettled();
      }

      handlers.onFailed({ failure: outcome.failure, uncertain: outcome.uncertain });
  }
}

type Reloaded = { kind: "loaded"; shift: Shift } | { kind: "failed"; failure: Failure };

function useCurrentShift(item: TeamShift) {
  const { api } = useServices();
  const [shift, setShift] = useState(item.shift);
  const reload = async (): Promise<Reloaded> => {
    try {
      const { data, error, response } = await api.GET("/api/v1/attendance/shifts/{id}/history", {
        params: { path: { id: item.shift.shiftId } },
      });
      if (data === undefined) {
        return { kind: "failed", failure: failureOf(response, error) };
      }

      setShift(data.shift);
      return { kind: "loaded", shift: data.shift };
    } catch (error) {
      return { kind: "failed", failure: failureFromError(error) };
    }
  };
  return { shift, reload };
}

function CurrentShift({ shift, name, zone }: { shift: Shift; name: string; zone: string }) {
  const { t, i18n } = useTranslation("team");
  const times = useShiftTimes(zone);
  return (
    <Stack spacing={0.5}>
      <Typography sx={{ fontWeight: 500 }}>
        {t("edit.shiftOf", {
          name,
          date: formatCalendarDate(shift.workDate, i18n.language, {
            weekday: "long",
            day: "numeric",
            month: "long",
          }),
        })}
      </Typography>
      <Typography sx={{ fontVariantNumeric: "tabular-nums" }}>
        {t("edit.current", { times: times(shift) })}
      </Typography>
    </Stack>
  );
}

export function CorrectShiftDialog({
  item,
  zone,
  actor,
  onClose,
  onSaved,
  onUnsettled,
}: {
  item: TeamShift;
  zone: string;
  actor: string;
  onClose: () => void;
  onSaved: (shift: Shift) => void;
  onUnsettled: () => void;
}) {
  const { t } = useTranslation("team");
  const { api } = useServices();
  const message = useFieldMessage();
  const { shift, reload } = useCurrentShift(item);
  const [trouble, setTrouble] = useState<Trouble>();
  const [stale, setStale] = useState(false);
  const [unchanged, setUnchanged] = useState(false);
  const { twice, ask, chosen, setChosen, forget } = useTimeChoices();
  const [initial, setInitial] = useState(() => wallTimes(item.shift, zone));
  const {
    register,
    control,
    handleSubmit,
    setError,
    clearErrors,
    getValues,
    setValue,
    formState: { errors, isSubmitting },
  } = useForm<CorrectForm>({
    resolver: zodResolver(correctForm),
    defaultValues: { ...initial, reason: "" },
  });
  const startValue = useWatch({ control, name: "start" });
  const endValue = useWatch({ control, name: "end" });
  const start = register("start", {
    onChange: () => {
      forget("start");
      setUnchanged(false);
    },
  });
  const end = register("end", {
    onChange: () => {
      forget("end");
      setUnchanged(false);
    },
  });
  const reasonField = register("reason");

  const submit = handleSubmit(async (values) => {
    setTrouble(undefined);
    if (initial.end !== "" && values.end === "") {
      setError("end", { type: "required" }, { shouldFocus: true });
      return;
    }

    const body: ShiftCorrection = { reason: values.reason };
    if (values.start !== initial.start) {
      body.start = withOffset(values.start, chosen.start);
    }

    if (values.end !== initial.end && values.end !== "") {
      body.end = withOffset(values.end, chosen.end);
    }

    if (body.start === undefined && body.end === undefined) {
      setUnchanged(true);
      return;
    }

    await settle(await correctShift(api, actor, shift, body), {
      onSaved,
      onUnsettled,
      onInvalid: (field, code, offsets) => {
        if (code === "offset-required" && isTimeName(field)) {
          ask(field, offsets);
        }

        if (field === "employeeId") {
          setTrouble({ failure: invalidFailure(code), uncertain: false });
          return;
        }

        setError(field, { type: "server", message: code }, { shouldFocus: true });
      },
      onStale: async () => {
        const reloaded = await reload();
        if (reloaded.kind === "failed") {
          setTrouble({ failure: reloaded.failure, uncertain: false });
          return;
        }

        if (reloaded.shift.status === "Voided") {
          setStale(false);
          setTrouble({ failure: voidedFailure, uncertain: false });
          return;
        }

        const current = wallTimes(reloaded.shift, zone);
        const entered = getValues();
        for (const name of timeNames) {
          if (entered[name] === initial[name] && current[name] !== initial[name]) {
            setValue(name, current[name]);
            forget(name);
          }
        }

        setInitial(current);
        setStale(true);
      },
      onFailed: setTrouble,
    });
  });

  return (
    <EditDialog
      title={t("edit.correctTitle")}
      onClose={onClose}
      onSubmit={(incomplete) => {
        if (!reportUnfinished(incomplete, setError)) {
          void submit();
        }
      }}
      busy={isSubmitting}
      submit={t("edit.save")}
      submitting={t("edit.saving")}
    >
      <CurrentShift shift={shift} name={personName(item)} zone={zone} />
      {stale && <Alert severity="warning">{t("edit.stale")}</Alert>}
      {unchanged && <Alert severity="info">{t("edit.nothingChanged")}</Alert>}
      <TroubleAlert trouble={trouble} />
      <TimeField
        label={t("edit.start")}
        registration={start}
        error={errors.start !== undefined}
        message={message("start", errors.start)}
        offsets={twice.start}
        chosen={chosen.start}
        onChoose={(offset) => {
          setChosen((current) => ({ ...current, start: offset }));
          clearErrors("start");
        }}
        value={startValue}
        required
      />
      <TimeField
        label={t("edit.end")}
        registration={end}
        error={errors.end !== undefined}
        message={message("end", errors.end)}
        offsets={twice.end}
        chosen={chosen.end}
        onChoose={(offset) => {
          setChosen((current) => ({ ...current, end: offset }));
          clearErrors("end");
        }}
        value={endValue}
        required={initial.end !== ""}
      />
      <ReasonField registration={reasonField} error={errors.reason} message={message} />
      <Typography variant="body2" color="text.secondary">
        {t("zone", { zone })}
      </Typography>
    </EditDialog>
  );
}

export function VoidShiftDialog({
  item,
  zone,
  actor,
  onClose,
  onSaved,
  onUnsettled,
}: {
  item: TeamShift;
  zone: string;
  actor: string;
  onClose: () => void;
  onSaved: (shift: Shift) => void;
  onUnsettled: () => void;
}) {
  const { t } = useTranslation("team");
  const { api } = useServices();
  const message = useFieldMessage();
  const { shift, reload } = useCurrentShift(item);
  const [trouble, setTrouble] = useState<Trouble>();
  const [stale, setStale] = useState(false);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<VoidForm>({ resolver: zodResolver(voidForm), defaultValues: { reason: "" } });
  const reasonField = register("reason");

  const submit = handleSubmit(async (values) => {
    setTrouble(undefined);
    await settle(await voidShift(api, actor, shift, values.reason), {
      onSaved,
      onUnsettled,
      onInvalid: (field, code) => {
        if (field === "reason") {
          setError(field, { type: "server", message: code }, { shouldFocus: true });
          return;
        }

        setTrouble({ failure: invalidFailure(code), uncertain: false });
      },
      onStale: async () => {
        const reloaded = await reload();
        if (reloaded.kind === "failed") {
          setTrouble({ failure: reloaded.failure, uncertain: false });
        } else if (reloaded.shift.status === "Voided") {
          setStale(false);
          setTrouble({ failure: voidedFailure, uncertain: false });
        } else {
          setStale(true);
        }
      },
      onFailed: setTrouble,
    });
  });

  return (
    <EditDialog
      title={t("edit.voidTitle")}
      onClose={onClose}
      onSubmit={() => void submit()}
      busy={isSubmitting}
      submit={t("edit.voidConfirm")}
      submitting={t("edit.voiding")}
      destructive
    >
      <CurrentShift shift={shift} name={personName(item)} zone={zone} />
      <Typography>{t("edit.voidIntro")}</Typography>
      {stale && <Alert severity="warning">{t("edit.staleVoid")}</Alert>}
      <TroubleAlert trouble={trouble} />
      <ReasonField registration={reasonField} error={errors.reason} message={message} />
    </EditDialog>
  );
}
