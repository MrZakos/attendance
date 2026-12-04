import { useQuery } from "@tanstack/react-query";
import { FailureError, failureOf } from "../api/problems";
import type { components } from "../api/schema";
import { useServices } from "../app/services";

export type DemoAccount = components["schemas"]["DemoAccountView"];

const demoAccountsQueryKey = ["demo-accounts"] as const;

const none: readonly DemoAccount[] = [];

export function useDemoAccounts(): readonly DemoAccount[] {
  const { api } = useServices();
  const { data } = useQuery({
    queryKey: demoAccountsQueryKey,
    queryFn: async (): Promise<DemoAccount[]> => {
      const { data: accounts, error, response } = await api.GET("/auth/demo-accounts");
      if (accounts === undefined) {
        throw new FailureError(failureOf(response, error));
      }

      return accounts;
    },
    staleTime: Infinity,
  });
  return data ?? none;
}
