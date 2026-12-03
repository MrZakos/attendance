import { anna, ben, former, kitchen, service } from "./team";

export const adminTeams = [
  { id: kitchen, name: "Kitchen", managers: [], version: "team-1" },
  { id: service, name: "Service", managers: [], version: "team-2" },
];

export const annaEmployee = {
  id: anna,
  personnelNumber: "P-1",
  displayName: "Anna Keller",
  signInName: "anna@demo",
  teamId: kitchen,
  status: "Active" as const,
  activated: true,
  accountActive: true,
  version: "AAAA.BBBB",
};

export const benEmployee = {
  id: ben,
  personnelNumber: "P-2",
  displayName: "Ben Huber",
  signInName: "ben@demo",
  teamId: null,
  status: "Active" as const,
  activated: false,
  accountActive: true,
  version: "CCCC.DDDD",
};

export const formerEmployee = {
  id: former,
  personnelNumber: "P-4",
  displayName: "Old Hand",
  signInName: "old@demo",
  teamId: kitchen,
  status: "Inactive" as const,
  activated: true,
  accountActive: true,
  version: "EEEE.FFFF",
};

export type TestEmployee = typeof annaEmployee | typeof benEmployee | typeof formerEmployee;

export function employeePage(items: readonly TestEmployee[], next: string | null = null) {
  return { items, next };
}
