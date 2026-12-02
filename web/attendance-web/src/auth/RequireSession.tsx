import { Navigate, Outlet, useLocation } from "react-router";
import { LoadFailure, Loading } from "../layout/LoadState";
import { signInLocation } from "./returnPath";
import { SecondStepNotice } from "./SecondStepNotice";
import { needsSecondStep, useSession } from "./session";

export function RequireSession() {
  const { data, isError, refetch } = useSession();
  const location = useLocation();

  if (data === undefined) {
    return isError ? <LoadFailure onRetry={() => void refetch()} /> : <Loading />;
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
