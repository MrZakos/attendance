import { zodResolver } from "@hookform/resolvers/zod";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Link from "@mui/material/Link";
import Paper from "@mui/material/Paper";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { useTranslation } from "react-i18next";
import { Link as RouterLink } from "react-router";
import { failureFromError, failureOf, readProblem, type Failure } from "../api/problems";
import { useServices } from "../app/services";
import { z } from "../app/validation";
import enAuth from "../i18n/en/auth.json";
import { ProblemAlert } from "./ProblemAlert";

export const shortestPassword = 12;
export const longestPassword = 128;

const activationForm = z
  .object({
    signInName: z.string().trim().min(1),
    code: z.string().trim().min(1),
    password: z.string().min(shortestPassword).max(longestPassword),
    repeat: z.string(),
  })
  .refine((values) => values.password === values.repeat, { path: ["repeat"] });

type ActivationForm = z.infer<typeof activationForm>;

type PasswordRule = keyof (typeof enAuth)["passwordRules"];

const passwordRules: ReadonlySet<string> = new Set(Object.keys(enAuth.passwordRules));

function isPasswordRule(code: string): code is PasswordRule {
  return passwordRules.has(code);
}

export function passwordRulesOf(body: unknown): PasswordRule[] {
  const problem = readProblem(body);
  if (problem?.code !== "password-rejected") {
    return [];
  }

  const rules = problem.errors?.password ?? [];
  return rules.length === 0
    ? ["unknown"]
    : rules.map((rule) => (isPasswordRule(rule) ? rule : "unknown"));
}

export function ActivatePage() {
  const { t } = useTranslation("auth");
  const { api } = useServices();
  const [failure, setFailure] = useState<Failure>();
  const [rules, setRules] = useState<PasswordRule[]>([]);
  const [activated, setActivated] = useState(false);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<ActivationForm>({
    resolver: zodResolver(activationForm),
    defaultValues: { signInName: "", code: "", password: "", repeat: "" },
  });

  const submit = handleSubmit(async ({ signInName, code, password }) => {
    setFailure(undefined);
    setRules([]);
    try {
      const { error, response } = await api.POST("/auth/activate", {
        body: { signInName, code, password },
      });
      if (response.ok) {
        setActivated(true);
        return;
      }

      const rejected = passwordRulesOf(error);
      if (rejected.length > 0) {
        setRules(rejected);
        setError("password", { type: "server" }, { shouldFocus: true });
        return;
      }

      setFailure(failureOf(response, error));
    } catch (error) {
      setFailure(failureFromError(error));
    }
  });

  const field = (name: keyof ActivationForm) => {
    const registered = register(name);
    return { ...registered, inputRef: registered.ref, ref: undefined };
  };

  const passwordError =
    errors.password === undefined
      ? undefined
      : errors.password.type === "too_big"
        ? t("activate.passwordTooLong")
        : t("activate.passwordTooShort");

  return (
    <Box sx={{ display: "flex", justifyContent: "center", px: 2, py: { xs: 3, sm: 6 } }}>
      <Paper variant="outlined" sx={{ width: "100%", maxWidth: 460, p: { xs: 2, sm: 4 } }}>
        <Stack spacing={2.5}>
          <Typography variant="h4" component="h1">
            {t("activate.title")}
          </Typography>
          {activated ? (
            <>
              <Alert severity="success">{t("activate.done")}</Alert>
              <Button component={RouterLink} to="/sign-in" variant="contained" size="large">
                {t("activate.signIn")}
              </Button>
            </>
          ) : (
            <Stack
              component="form"
              noValidate
              spacing={2.5}
              onSubmit={(event) => void submit(event)}
            >
              <Typography>{t("activate.intro")}</Typography>
              {failure !== undefined && <ProblemAlert failure={failure} />}
              <TextField
                {...field("signInName")}
                label={t("signIn.signInName")}
                autoComplete="username"
                autoCapitalize="none"
                spellCheck={false}
                required
                error={errors.signInName !== undefined}
                helperText={errors.signInName === undefined ? undefined : t("signIn.nameRequired")}
              />
              <TextField
                {...field("code")}
                label={t("activate.code")}
                autoComplete="one-time-code"
                autoCapitalize="characters"
                spellCheck={false}
                required
                error={errors.code !== undefined}
                helperText={errors.code === undefined ? undefined : t("activate.codeRequired")}
              />
              <TextField
                {...field("password")}
                label={t("activate.newPassword")}
                type="password"
                autoComplete="new-password"
                required
                error={errors.password !== undefined || rules.length > 0}
                helperText={
                  rules.length > 0
                    ? rules.map((rule) => t(`passwordRules.${rule}`)).join(" ")
                    : (passwordError ?? t("activate.passwordHint"))
                }
              />
              <TextField
                {...field("repeat")}
                label={t("activate.repeatPassword")}
                type="password"
                autoComplete="new-password"
                required
                error={errors.repeat !== undefined}
                helperText={errors.repeat === undefined ? undefined : t("activate.passwordsDiffer")}
              />
              <Button type="submit" variant="contained" size="large" disabled={isSubmitting}>
                {isSubmitting ? t("activate.submitting") : t("activate.submit")}
              </Button>
              <Link component={RouterLink} to="/sign-in" sx={{ alignSelf: "center" }}>
                {t("activate.signIn")}
              </Link>
            </Stack>
          )}
        </Stack>
      </Paper>
    </Box>
  );
}
