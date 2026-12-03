import { Navigate, Outlet, useLocation } from "react-router";
import { failureFromError } from "../api/problems";
import { LoadFailure, Loading } from "../layout/LoadState";
import { enrolPath, signInLocation } from "./returnPath";
import { needsSecondStep, useSession, type Role } from "./session";

export function RequireSession({ allowEnrolment = false }: { allowEnrolment?: boolean }) {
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

  if (needsSecondStep(data) && !allowEnrolment) {
    return <Navigate to={enrolPath} replace />;
  }

  return <Outlet />;
}

export function RequireRole({ needs }: { needs: Role | readonly Role[] }) {
  const { data } = useSession();
  const wanted: readonly Role[] = typeof needs === "string" ? [needs] : needs;
  return wanted.some((role) => data?.roles.includes(role) === true) ? (
    <Outlet />
  ) : (
    <Navigate to="/" replace />
  );
}
