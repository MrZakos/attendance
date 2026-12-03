import { queryOptions } from "@tanstack/react-query";
import type { ApiClient } from "../api/client";
import { FailureError, failureOf } from "../api/problems";
import type { components } from "../api/schema";

export type People = components["schemas"]["PeopleResponse"];

export type Person = components["schemas"]["PersonItemResponse"];

export type TeamShift = components["schemas"]["ShiftListItemResponse"];

export const teamQueryKey = ["team"] as const;

export function peopleQuery(api: ApiClient) {
  return queryOptions({
    queryKey: [...teamQueryKey, "people"],
    queryFn: async (): Promise<People> => {
      const { data, error, response } = await api.GET("/api/v1/attendance/people");
      if (data === undefined) {
        throw new FailureError(failureOf(response, error));
      }

      return data;
    },
    staleTime: 60_000,
  });
}

export function personName(person: { displayName: string | null; personnelNumber: string }) {
  return person.displayName ?? person.personnelNumber;
}

export function reachedTeam(people: People | undefined, wanted: string | null): string | undefined {
  return wanted !== null && people?.teams.some((team) => team.id === wanted) === true
    ? wanted
    : undefined;
}

export function reachedPerson(
  people: People | undefined,
  wanted: string | null,
): string | undefined {
  return wanted !== null && people?.people.some((person) => person.employeeId === wanted) === true
    ? wanted
    : undefined;
}
