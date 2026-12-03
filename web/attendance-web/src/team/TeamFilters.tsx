import TextField from "@mui/material/TextField";
import { useTranslation } from "react-i18next";
import type { People, Person } from "./people";

export const shiftFlags = ["missing-clock-out", "manual", "corrected", "voided"] as const;

export type ShiftFlag = (typeof shiftFlags)[number];

const flagLabels = {
  "missing-clock-out": "shift.missingClockOut",
  manual: "shift.manual",
  corrected: "shift.corrected",
  voided: "shift.voided",
} as const;

export function isShiftFlag(value: string | null): value is ShiftFlag {
  return value !== null && (shiftFlags as readonly string[]).includes(value);
}

export function TeamFilter({
  teams,
  value,
  onChange,
}: {
  teams: readonly { id: string; name: string }[];
  value: string | undefined;
  onChange: (team: string | undefined) => void;
}) {
  const { t } = useTranslation("team");
  return (
    <TextField
      select
      label={t("filters.team")}
      value={value ?? ""}
      onChange={(event) => onChange(event.target.value === "" ? undefined : event.target.value)}
      slotProps={{ select: { native: true }, inputLabel: { shrink: true } }}
      sx={{ flex: 1, minWidth: 0 }}
    >
      <option value="">{t("filters.allTeams")}</option>
      {teams.map((team) => (
        <option key={team.id} value={team.id}>
          {team.name}
        </option>
      ))}
    </TextField>
  );
}

export function PersonFilter({
  people,
  team,
  value,
  onChange,
}: {
  people: People;
  team: string | undefined;
  value: string | undefined;
  onChange: (person: string | undefined) => void;
}) {
  const { t } = useTranslation("team");
  const label = usePersonLabel();
  const shown = people.people.filter(
    (person) => team === undefined || person.teamId === team || person.employeeId === value,
  );
  return (
    <TextField
      select
      label={t("filters.person")}
      value={value ?? ""}
      onChange={(event) => onChange(event.target.value === "" ? undefined : event.target.value)}
      slotProps={{ select: { native: true }, inputLabel: { shrink: true } }}
      sx={{ flex: 1, minWidth: 0 }}
    >
      <option value="">{t("filters.allPeople")}</option>
      {shown.map((person) => (
        <option key={person.employeeId} value={person.employeeId}>
          {label(person)}
        </option>
      ))}
    </TextField>
  );
}

export function usePersonLabel() {
  const { t } = useTranslation("team");
  return (person: Person) => {
    const text =
      person.displayName === null
        ? person.personnelNumber
        : t("filters.personOption", { name: person.displayName, number: person.personnelNumber });
    return person.active ? text : t("filters.formerOption", { person: text });
  };
}

export function FlagFilter({
  value,
  onChange,
}: {
  value: ShiftFlag | undefined;
  onChange: (flag: ShiftFlag | undefined) => void;
}) {
  const { t } = useTranslation(["team", "clock"]);
  return (
    <TextField
      select
      label={t("filters.mark")}
      value={value ?? ""}
      onChange={(event) =>
        onChange(isShiftFlag(event.target.value) ? event.target.value : undefined)
      }
      slotProps={{ select: { native: true }, inputLabel: { shrink: true } }}
      sx={{ flex: 1, minWidth: 0 }}
    >
      <option value="">{t("filters.allMarks")}</option>
      {shiftFlags.map((flag) => (
        <option key={flag} value={flag}>
          {t(flagLabels[flag], { ns: "clock" })}
        </option>
      ))}
    </TextField>
  );
}
