import Snackbar from "@mui/material/Snackbar";
import type { Failure } from "../api/problems";
import { ProblemAlert } from "./ProblemAlert";

export function SignOutFailure({
  failure,
  onClose,
}: {
  failure: Failure | undefined;
  onClose: () => void;
}) {
  if (failure === undefined) {
    return null;
  }

  return (
    <Snackbar open anchorOrigin={{ vertical: "top", horizontal: "center" }} onClose={onClose}>
      <ProblemAlert failure={failure} onClose={onClose} />
    </Snackbar>
  );
}
