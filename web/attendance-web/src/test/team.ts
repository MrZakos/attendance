export const kitchen = "7a1d0c2e-0000-4000-8000-0000000000a1";

export const service = "7a1d0c2e-0000-4000-8000-0000000000a2";

export const anna = "5e0c1b7d-0000-4000-8000-0000000000e1";

export const ben = "5e0c1b7d-0000-4000-8000-0000000000e2";

export const lea = "5e0c1b7d-0000-4000-8000-0000000000e3";

export const former = "5e0c1b7d-0000-4000-8000-0000000000e4";

export const teamPeople = {
  teams: [
    { id: kitchen, name: "Kitchen" },
    { id: service, name: "Service" },
  ],
  people: [
    {
      employeeId: anna,
      personnelNumber: "P-1",
      displayName: "Anna Keller",
      teamId: kitchen,
      active: true,
    },
    {
      employeeId: ben,
      personnelNumber: "P-2",
      displayName: "Ben Huber",
      teamId: kitchen,
      active: true,
    },
    {
      employeeId: lea,
      personnelNumber: "P-3",
      displayName: "Lea Frei",
      teamId: service,
      active: true,
    },
    {
      employeeId: former,
      personnelNumber: "P-4",
      displayName: "Old Hand",
      teamId: kitchen,
      active: false,
    },
  ],
};

export function zurichTime(utc: string, verified = true) {
  return {
    local: utc,
    utc,
    timeZone: "Europe/Zurich",
    source: verified ? "time.now" : "manual",
    verified,
  };
}

export type TestShift = {
  shiftId: string;
  status: string;
  workDate: string;
  clockIn: ReturnType<typeof zurichTime>;
  clockOut: ReturnType<typeof zurichTime> | null;
  durationSeconds: number | null;
  manual: boolean;
  corrected: boolean;
  version: string;
};

export function closedShift(id: string, workDate: string, start: string, end: string): TestShift {
  return {
    shiftId: id,
    status: "Closed",
    workDate,
    clockIn: zurichTime(start),
    clockOut: zurichTime(end),
    durationSeconds: (Date.parse(end) - Date.parse(start)) / 1000,
    manual: false,
    corrected: false,
    version: "3",
  };
}

export function listed(person: (typeof teamPeople.people)[number], shift: TestShift) {
  return {
    employeeId: person.employeeId,
    personnelNumber: person.personnelNumber,
    displayName: person.displayName,
    teamId: person.teamId,
    shift,
  };
}
