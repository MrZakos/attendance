import { zodResolver } from "@hookform/resolvers/zod";
import Fingerprint from "@mui/icons-material/Fingerprint";
import Visibility from "@mui/icons-material/Visibility";
import VisibilityOff from "@mui/icons-material/VisibilityOff";
import Alert from "@mui/material/Alert";
import Button from "@mui/material/Button";
import IconButton from "@mui/material/IconButton";
import InputAdornment from "@mui/material/InputAdornment";
import Link from "@mui/material/Link";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { useTranslation } from "react-i18next";
import { failureFromError, failureOf, type Failure } from "../api/problems";
import type { components } from "../api/schema";
import { useServices } from "../app/services";
import { z } from "../app/validation";
import { ProblemAlert } from "./ProblemAlert";
import { useRefreshIdentity, useResetIdentity } from "./session";
import {
  PasskeyCancelled,
  PasskeyUnavailable,
  passkeysSupported,
  signWithPasskey,
} from "./webauthn";

export type SignInNext = components["schemas"]["SignInView"]["next"];

type Step = "password" | "authenticator" | "recovery" | "passkey";

type StepMessage =
  | "codeRejected"
  | "recoveryRejected"
  | "passkeyRejected"
  | "passkeyCancelled"
  | "passkeyUnsupported";

type Answer = {
  data?: { next: SignInNext };
  error?: unknown;
  response: Response;
};

export type SignInStepsProps = {
  fixedName?: string;
  keepData?: boolean;
  onSignedIn: () => unknown;
  onEnrolmentNeeded: () => unknown;
};

const passwordForm = z.object({
  signInName: z.string().trim().min(1),
  password: z.string().min(1),
});

type PasswordForm = z.infer<typeof passwordForm>;

const sixDigits = /^\d{6}$/;

const codeForm = z.object({ code: z.string() });

type CodeForm = z.infer<typeof codeForm>;

export function SignInSteps({
  fixedName,
  keepData = false,
  onSignedIn,
  onEnrolmentNeeded,
}: SignInStepsProps) {
  const { t } = useTranslation("auth");
  const { api } = useServices();
  const resetIdentity = useResetIdentity();
  const refreshIdentity = useRefreshIdentity();
  const [step, setStep] = useState<Step>("password");
  const [failure, setFailure] = useState<Failure>();
  const [message, setMessage] = useState<StepMessage>();

  const clear = () => {
    setFailure(undefined);
    setMessage(undefined);
  };

  const goTo = (next: Step) => {
    clear();
    setStep(next);
  };

  const proceed = async (next: SignInNext) => {
    if (next === "authenticator" || next === "passkey") {
      goTo(next);
      return;
    }

    await (keepData ? refreshIdentity() : resetIdentity());
    await (next === "enrol-mfa" ? onEnrolmentNeeded() : onSignedIn());
  };

  const settle = async (answer: Promise<Answer>, rejected?: StepMessage) => {
    clear();
    try {
      const { data, error, response } = await answer;
      if (data !== undefined) {
        await proceed(data.next);
        return;
      }

      if (response.status === 401 && rejected !== undefined) {
        setMessage(rejected);
        return;
      }

      setFailure(failureOf(response, error));
    } catch (error) {
      setFailure(failureFromError(error));
    }
  };

  const confirmWithPasskey = async () => {
    clear();
    try {
      const { data: options, error, response } = await api.POST("/auth/passkey/request-options");
      if (options === undefined) {
        setFailure(failureOf(response, error));
        return;
      }

      const credential = await signWithPasskey(options);
      await settle(
        api.POST("/auth/sign-in/passkey", { body: { credential, name: null } }),
        "passkeyRejected",
      );
    } catch (error) {
      if (error instanceof PasskeyCancelled) {
        setMessage("passkeyCancelled");
      } else if (error instanceof PasskeyUnavailable) {
        setMessage("passkeyUnsupported");
      } else {
        setFailure(failureFromError(error));
      }
    }
  };

  const startAgain = (
    <Link component="button" type="button" onClick={() => goTo("password")}>
      {t("steps.startAgain")}
    </Link>
  );

  return (
    <Stack spacing={2.5}>
      {failure !== undefined && <ProblemAlert failure={failure} />}
      {message !== undefined && <Alert severity="error">{t(`steps.${message}`)}</Alert>}
      {step === "password" && (
        <PasswordStep
          fixedName={fixedName}
          onSubmit={(values) => settle(api.POST("/auth/sign-in", { body: values }))}
          onPasskey={passkeysSupported() ? () => goTo("passkey") : undefined}
        />
      )}
      {step === "authenticator" && (
        <>
          <CodeStep
            title={t("steps.authenticatorTitle")}
            label={t("steps.code")}
            numeric
            onSubmit={(code) =>
              settle(api.POST("/auth/sign-in/authenticator", { body: { code } }), "codeRejected")
            }
          />
          <Link component="button" type="button" onClick={() => goTo("recovery")}>
            {t("steps.useRecoveryCode")}
          </Link>
          {startAgain}
        </>
      )}
      {step === "recovery" && (
        <>
          <CodeStep
            title={t("steps.recoveryTitle")}
            label={t("steps.recoveryCode")}
            numeric={false}
            onSubmit={(code) =>
              settle(
                api.POST("/auth/sign-in/recovery-code", { body: { code } }),
                "recoveryRejected",
              )
            }
          />
          <Link component="button" type="button" onClick={() => goTo("authenticator")}>
            {t("steps.useAuthenticator")}
          </Link>
          {startAgain}
        </>
      )}
      {step === "passkey" && (
        <>
          <PasskeyStep onUse={confirmWithPasskey} />
          {startAgain}
        </>
      )}
    </Stack>
  );
}

function PasswordStep({
  fixedName,
  onSubmit,
  onPasskey,
}: {
  fixedName: string | undefined;
  onSubmit: (values: PasswordForm) => Promise<void>;
  onPasskey: (() => void) | undefined;
}) {
  const { t } = useTranslation("auth");
  const [showPassword, setShowPassword] = useState(false);
  const {
    register,
    handleSubmit,
    resetField,
    formState: { errors, isSubmitting },
  } = useForm<PasswordForm>({
    resolver: zodResolver(passwordForm),
    defaultValues: { signInName: fixedName ?? "", password: "" },
  });
  const name = register("signInName");
  const password = register("password");

  const submit = handleSubmit(async (values) => {
    await onSubmit(values);
    resetField("password");
  });

  return (
    <Stack component="form" noValidate spacing={2.5} onSubmit={(event) => void submit(event)}>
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
        slotProps={{ htmlInput: { readOnly: fixedName !== undefined } }}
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
      {onPasskey !== undefined && (
        <Button variant="outlined" startIcon={<Fingerprint />} onClick={onPasskey} fullWidth>
          {t("reauth.usePasskey")}
        </Button>
      )}
    </Stack>
  );
}

function CodeStep({
  title,
  label,
  numeric,
  onSubmit,
}: {
  title: string;
  label: string;
  numeric: boolean;
  onSubmit: (code: string) => Promise<void>;
}) {
  const { t } = useTranslation("auth");
  const {
    register,
    handleSubmit,
    setError,
    resetField,
    formState: { errors, isSubmitting },
  } = useForm<CodeForm>({ resolver: zodResolver(codeForm), defaultValues: { code: "" } });
  const code = register("code");

  const submit = handleSubmit(async ({ code: typed }) => {
    const value = numeric ? typed.replaceAll(/\s/g, "") : typed.trim();
    if (numeric ? !sixDigits.test(value) : value.length === 0) {
      setError("code", { type: "required" });
      return;
    }

    await onSubmit(value);
    resetField("code");
  });

  return (
    <Stack component="form" noValidate spacing={2.5} onSubmit={(event) => void submit(event)}>
      <Typography variant="h6" component="h2">
        {title}
      </Typography>
      <TextField
        {...code}
        inputRef={code.ref}
        label={label}
        autoComplete="one-time-code"
        autoCapitalize="none"
        spellCheck={false}
        required
        error={errors.code !== undefined}
        helperText={
          errors.code === undefined
            ? undefined
            : numeric
              ? t("steps.codeRequired")
              : t("steps.recoveryRequired")
        }
        fullWidth
        slotProps={{ htmlInput: { inputMode: numeric ? "numeric" : "text" } }}
      />
      <Button type="submit" variant="contained" size="large" disabled={isSubmitting} fullWidth>
        {isSubmitting ? t("steps.verifying") : t("steps.verify")}
      </Button>
    </Stack>
  );
}

function PasskeyStep({ onUse }: { onUse: () => Promise<void> }) {
  const { t } = useTranslation("auth");
  const [waiting, setWaiting] = useState(false);

  const use = async () => {
    setWaiting(true);
    try {
      await onUse();
    } finally {
      setWaiting(false);
    }
  };

  return (
    <Stack spacing={2.5}>
      <Typography variant="h6" component="h2">
        {t("steps.passkeyTitle")}
      </Typography>
      <Typography>{t("steps.passkeyBody")}</Typography>
      <Button
        variant="contained"
        size="large"
        startIcon={<Fingerprint />}
        disabled={waiting}
        onClick={() => void use()}
        fullWidth
      >
        {waiting ? t("steps.passkeyWaiting") : t("steps.usePasskey")}
      </Button>
    </Stack>
  );
}
