import { QueryClient } from "@tanstack/react-query";
import { createContext, useContext } from "react";
import { createApi, type Antiforgery, type ApiClient, type Send } from "../api/client";

export const sessionQueryKey = ["session"] as const;

export type Services = {
  api: ApiClient;
  antiforgery: Antiforgery;
  queryClient: QueryClient;
};

export function createServices(baseUrl: string, send?: Send): Services {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: 1 } },
  });
  const { api, antiforgery } = createApi({
    baseUrl,
    send,
    onUnauthorized: () => {
      void queryClient.invalidateQueries({ queryKey: sessionQueryKey });
    },
  });
  return { api, antiforgery, queryClient };
}

export const ServicesContext = createContext<Services | undefined>(undefined);

export function useServices(): Services {
  const services = useContext(ServicesContext);
  if (services === undefined) {
    throw new Error("useServices needs a ServicesContext provider above it.");
  }

  return services;
}
