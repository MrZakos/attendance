import { useState } from "react";
import { failureFromError, failureOf, type Failure } from "../api/problems";
import { leavePage } from "../app/leavePage";
import { useServices } from "../app/services";
import { signInPath } from "./returnPath";

export type SignOut = {
  signOut: () => void;
  signingOut: boolean;
  failure: Failure | undefined;
  dismissFailure: () => void;
};

export function useSignOut(): SignOut {
  const { api } = useServices();
  const [signingOut, setSigningOut] = useState(false);
  const [failure, setFailure] = useState<Failure>();

  const fail = (reason: Failure) => {
    setFailure(reason);
    setSigningOut(false);
  };

  const leave = async () => {
    try {
      const { response, error } = await api.POST("/auth/sign-out");
      if (response.ok || response.status === 401) {
        leavePage(signInPath);
        return;
      }

      fail(failureOf(response, error));
    } catch (reason) {
      fail(failureFromError(reason));
    }
  };

  const signOut = () => {
    setSigningOut(true);
    setFailure(undefined);
    void leave();
  };

  return { signOut, signingOut, failure, dismissFailure: () => setFailure(undefined) };
}
