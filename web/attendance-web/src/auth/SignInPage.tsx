import Box from "@mui/material/Box";
import Link from "@mui/material/Link";
import Paper from "@mui/material/Paper";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import { useTranslation } from "react-i18next";
import { Navigate, Link as RouterLink, useNavigate, useSearchParams } from "react-router";
import { useDemoAccounts } from "./demoAccounts";
import { enrolPath, safeReturnPath } from "./returnPath";
import { needsSecondStep, useSession } from "./session";
import { SignInSteps } from "./SignInSteps";

export function SignInPage() {
  const { t } = useTranslation("auth");
  const session = useSession();
  const demoAccounts = useDemoAccounts();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const returnTo = safeReturnPath(searchParams.get("returnTo"), window.location.origin);

  if (session.data?.signedIn === true) {
    return <Navigate to={needsSecondStep(session.data) ? enrolPath : returnTo} replace />;
  }

  return (
    <Box
      sx={{
        display: "flex",
        flexDirection: "column",
        alignItems: "center",
        gap: 2,
        px: 2,
        py: { xs: 3, sm: 6 },
      }}
    >
      <Paper variant="outlined" sx={{ width: "100%", maxWidth: 420, p: { xs: 2, sm: 4 } }}>
        <Stack spacing={2.5}>
          <Typography variant="h4" component="h1">
            {t("signIn.title")}
          </Typography>
          <SignInSteps
            demoAccounts={demoAccounts}
            onSignedIn={() => navigate(returnTo, { replace: true })}
            onEnrolmentNeeded={() => navigate(enrolPath, { replace: true })}
          />
        </Stack>
      </Paper>
      <Link component={RouterLink} to="/activate">
        {t("signIn.activate")}
      </Link>
      <Link component={RouterLink} to="/about">
        {t("nav.about", { ns: "common" })}
      </Link>
    </Box>
  );
}
