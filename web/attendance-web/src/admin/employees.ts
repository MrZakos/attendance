import { queryOptions } from "@tanstack/react-query";
import type { ApiClient } from "../api/client";
import { FailureError, failureOf } from "../api/problems";
import type { components } from "../api/schema";
import { z } from "../app/validation";
import type { Session } from "../auth/session";

export type Employee = components["schemas"]["EmployeeResponse"];

export type Team = components["schemas"]["TeamResponse"];

export type EmployeeStatus = components["schemas"]["EmployeeStatus"];

export const adminQueryKey = ["admin"] as const;

export const employeesQueryKey = [...adminQueryKey, "employees"] as const;

export function teamsQuery(api: ApiClient) {
  return queryOptions({
    queryKey: [...adminQueryKey, "teams"],
    queryFn: async () => {
      const { data, error, response } = await api.GET("/api/v1/teams");
      if (data === undefined) {
        throw new FailureError(failureOf(response, error));
      }

      return data.toSorted((left, right) => left.name.localeCompare(right.name));
    },
  });
}

export function employeeQuery(api: ApiClient, id: string) {
  return queryOptions({
    queryKey: [...employeesQueryKey, "one", id],
    queryFn: async () => {
      const { data, error, response } = await api.GET("/api/v1/employees/{id}", {
        params: { path: { id } },
      });
      if (data === undefined) {
        throw new FailureError(failureOf(response, error));
      }

      return data;
    },
  });
}

export const employeeFields = {
  personnelNumber: z
    .string()
    .trim()
    .regex(/^[A-Za-z0-9._/-]{1,50}$/)
    .regex(/[A-Za-z0-9]/),
  displayName: z.string().trim().min(1).max(200),
};

export function companyCodeOf(session: Session | undefined): string {
  const name = session?.signInName ?? "";
  return name.slice(name.lastIndexOf("@") + 1);
}

export function isEmployeeStatus(value: string | null): value is EmployeeStatus {
  return value === "Active" || value === "Inactive";
}

export function statesDisagree(employee: Employee): boolean {
  return employee.accountActive !== (employee.status === "Active");
}

export function teamNames(teams: readonly Team[] | undefined): ReadonlyMap<string, string> {
  return new Map((teams ?? []).map((team) => [team.id, team.name]));
}
