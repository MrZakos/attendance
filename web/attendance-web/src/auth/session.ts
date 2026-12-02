import { queryOptions, useQuery } from "@tanstack/react-query";
import { useCallback } from "react";
import type { ApiClient } from "../api/client";
import { FailureError, failureOf } from "../api/problems";
import type { components } from "../api/schema";
import { sessionQueryKey, useServices } from "../app/services";
import { shownTimeZone } from "../format/dateTime";

export type Session = components["schemas"]["SessionView"];

export const roles = ["Employee", "Manager", "CompanyAdmin", "Operator"] as const;

export type Role = (typeof roles)[number];

export const platformTimeZone = "Europe/Zurich";

export function sessionQuery(api: ApiClient) {
  return queryOptions({
    queryKey: sessionQueryKey,
    queryFn: async (): Promise<Session> => {
      const { data, error, response } = await api.GET("/auth/session");
      if (data === undefined) {
        throw new FailureError(failureOf(response, error));
      }

      return data;
    },
  });
}

export function useSession() {
  const { api } = useServices();
  return useQuery(sessionQuery(api));
}

export function useResetIdentity(): () => Promise<void> {
  const { antiforgery, queryClient } = useServices();
  return useCallback(async () => {
    antiforgery.forget();
    await queryClient.resetQueries();
  }, [antiforgery, queryClient]);
}

export function useRefreshIdentity(): () => Promise<void> {
  const { antiforgery, queryClient } = useServices();
  return useCallback(async () => {
    antiforgery.forget();
    await queryClient.invalidateQueries();
  }, [antiforgery, queryClient]);
}

export function knownRoles(session: Session): Role[] {
  return roles.filter((role) => session.roles.includes(role));
}

export function needsSecondStep(session: Session): boolean {
  return session.mfaRequired && !session.mfaSatisfied;
}

export function displayTimeZone(session: Session): string {
  return shownTimeZone(session.timeZone ?? platformTimeZone, platformTimeZone);
}
