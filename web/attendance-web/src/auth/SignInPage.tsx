import { zodResolver } from "@hookform/resolvers/zod";
import Visibility from "@mui/icons-material/Visibility";
import VisibilityOff from "@mui/icons-material/VisibilityOff";
import Alert from "@mui/material/Alert";
import AlertTitle from "@mui/material/AlertTitle";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import IconButton from "@mui/material/IconButton";
import InputAdornment from "@mui/material/InputAdornment";
import Link from "@mui/material/Link";
import Paper from "@mui/material/Paper";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { useTranslation } from "react-i18next";
import { Navigate, Link as RouterLink, useNavigate, useSearchParams } from "react-router";
import { z } from "../app/validation";
import { failureFromError, failureOf, type Failure } from "../api/problems";
import { useServices } from "../app/services";
import { ProblemAlert } from "./ProblemAlert";
import { safeReturnPath } from "./returnPath";
import { needsSecondStep, useResetIdentity, useSession } from "./session";
import { SecondStepNotice } from "./SecondStepNotice";

const signInForm = z.object({
  signInName: z.string().trim().min(1),
  password: z.string().min(1),
});

type SignInForm = z.infer<typeof signInForm>;

export function SignInPage() {
  const { t } = useTranslation("auth");
  const { api } = useServices();
  const session = useSession();
  const resetIdentity = useResetIdentity();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const [failure, setFailure] = useState<Failure>();
  const [secondStep, setSecondStep] = useState(false);
  const [showPassword, setShowPassword] = useState(false);
  const {
    register,
    resetField,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<SignInForm>({
    resolver: zodResolver(signInForm),
    defaultValues: { signInName: "", password: "" },
  });

  const returnTo = safeReturnPath(searchParams.get("returnTo"), window.location.origin);
  const signedIn = session.data?.signedIn === true;

  if (signedIn && session.data !== undefined && needsSecondStep(session.data)) {
    return <SecondStepNotice />;
  }

  if (signedIn) {
    return <Navigate to={returnTo} replace />;
  }

  const submit = handleSubmit(async (values) => {
    setFailure(undefined);
    setSecondStep(false);
    try {
      const { data, error, response } = await api.POST("/auth/sign-in", { body: values });
      if (data === undefined) {
        setFailure(failureOf(response, error));
        return;
      }

      await resetIdentity();
      if (data.next === "signed-in") {
        await navigate(returnTo, { replace: true });
        return;
      }

      resetField("password");
      setSecondStep(true);
    } catch (error) {
      setFailure(failureFromError(error));
    }
  });

  const name = register("signInName");
  const password = register("password");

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
      <Paper
        component="form"
        noValidate
        variant="outlined"
        onSubmit={(event) => void submit(event)}
        sx={{ width: "100%", maxWidth: 420, p: { xs: 2, sm: 4 } }}
      >
        <Stack spacing={2.5}>
          <Typography variant="h4" component="h1">
            {t("signIn.title")}
          </Typography>
          {failure !== undefined && <ProblemAlert failure={failure} />}
          {secondStep && (
            <Alert severity="info">
              <AlertTitle>{t("secondStep.title", { ns: "common" })}</AlertTitle>
              {t("secondStep.body", { ns: "common" })}
            </Alert>
          )}
          <TextField
            {...name}
            inputRef={name.ref}
            label={t("signIn.signInName")}
            autoComplete="username"
            autoCapitalize="none"
            spellCheck={false}
            required
            error={errors.signInName !== undefined}
            helperText={errors.signInName === undefined ? undefined : t("signIn.nameRequired")}
            fullWidth
          />
          <TextField
            {...password}
            inputRef={password.ref}
            label={t("signIn.password")}
            type={showPassword ? "text" : "password"}
            autoComplete="current-password"
            required
            error={errors.password !== undefined}
            helperText={errors.password === undefined ? undefined : t("signIn.passwordRequired")}
            fullWidth
            slotProps={{
              input: {
                endAdornment: (
                  <InputAdornment position="end">
                    <IconButton
                      aria-label={t("signIn.showPassword")}
                      aria-pressed={showPassword}
                      onClick={() => setShowPassword((shown) => !shown)}
                      edge="end"
                    >
                      {showPassword ? <VisibilityOff /> : <Visibility />}
                    </IconButton>
                  </InputAdornment>
                ),
              },
            }}
          />
          <Button type="submit" variant="contained" size="large" disabled={isSubmitting} fullWidth>
            {isSubmitting ? t("signIn.submitting") : t("signIn.submit")}
          </Button>
        </Stack>
      </Paper>
      <Link component={RouterLink} to="/about">
        {t("nav.about", { ns: "common" })}
      </Link>
    </Box>
  );
}
