import { Navigate, Outlet, useLocation } from "react-router";
import { failureFromError } from "../api/problems";
import { LoadFailure, Loading } from "../layout/LoadState";
import { signInLocation } from "./returnPath";
import { SecondStepNotice } from "./SecondStepNotice";
import { needsSecondStep, useSession } from "./session";

export function RequireSession() {
  const { data, error, refetch } = useSession();
  const location = useLocation();

  if (data === undefined) {
    return error === null ? (
      <Loading />
    ) : (
      <LoadFailure failure={failureFromError(error)} onRetry={() => void refetch()} />
    );
  }

  if (!data.signedIn) {
    return (
      <Navigate
        to={signInLocation(`${location.pathname}${location.search}${location.hash}`)}
        replace
      />
    );
  }

  if (needsSecondStep(data)) {
    return <SecondStepNotice />;
  }

  return <Outlet />;
}
