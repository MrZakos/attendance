import { useState } from "react";
import { useServices } from "../app/services";
import { signInPath } from "./returnPath";

export function useSignOut(): { signOut: () => void; signingOut: boolean } {
  const { api } = useServices();
  const [signingOut, setSigningOut] = useState(false);

  const signOut = () => {
    setSigningOut(true);
    void api
      .POST("/auth/sign-out")
      .catch(() => undefined)
      .then(() => window.location.assign(signInPath));
  };

  return { signOut, signingOut };
}
