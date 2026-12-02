import { useState } from "react";
import { failureFromError, type Failure } from "../api/problems";
import { passkeyMessageOf, type PasskeyMessage } from "./passkeys";

export type Action = {
  busy: boolean;
  failure: Failure | undefined;
  message: PasskeyMessage | undefined;
  fail: (failure: Failure) => void;
  run: (work: () => Promise<void>) => Promise<void>;
};

export function useAction(): Action {
  const [busy, setBusy] = useState(false);
  const [failure, setFailure] = useState<Failure>();
  const [message, setMessage] = useState<PasskeyMessage>();

  const run = async (work: () => Promise<void>) => {
    setBusy(true);
    setFailure(undefined);
    setMessage(undefined);
    try {
      await work();
    } catch (error) {
      const passkeyMessage = passkeyMessageOf(error);
      if (passkeyMessage === undefined) {
        setFailure(failureFromError(error));
      } else {
        setMessage(passkeyMessage);
      }
    } finally {
      setBusy(false);
    }
  };

  return { busy, failure, message, fail: setFailure, run };
}
