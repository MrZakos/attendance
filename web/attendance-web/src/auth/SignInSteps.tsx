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
import { useEffect, useState } from "react";
import { useForm } from "react-hook-form";
import { useTranslation } from "react-i18next";
import { failureFromError, failureOf, type Failure } from "../api/problems";
import type { components } from "../api/schema";
import { useServices } from "../app/services";
import { z } from "../app/validation";
import { StepHeading } from "../layout/StepHeading";
import { authenticatorCode } from "./codes";
import type { DemoAccount } from "./demoAccounts";
import { DemoSignIn } from "./DemoSignIn";
import { passkeyMessageOf, type PasskeyMessage } from "./passkeys";
import { ProblemAlert } from "./ProblemAlert";
import { useRefreshIdentity, useResetIdentity } from "./session";
import { passkeysSupported, signWithPasskey } from "./webauthn";

export type SignInNext = components["schemas"]["SignInView"]["next"];

type Step = "password" | "authenticator" | "recovery" | "passkey";

type StepMessage = "codeRejected" | "recoveryRejected" | "passkeyRejected" | PasskeyMessage;

type Answer = {
  data?: { next: SignInNext };
  error?: unknown;
  response: Response;
};

export type SignInStepsProps = {
  fixedName?: string;
  keepData?: boolean;
  passkeyOnly?: boolean;
  demoAccounts?: readonly DemoAccount[];
  onSignedIn: () => unknown;
  onEnrolmentNeeded: () => unknown;
};

const noDemoAccounts: readonly DemoAccount[] = [];

const passwordForm = z.object({
  signInName: z.string().trim().min(1),
  password: z.string().min(1),
});

type PasswordForm = z.infer<typeof passwordForm>;

const codeForm = z.object({ code: z.string() });

type CodeForm = z.infer<typeof codeForm>;

export function SignInSteps({
  fixedName,
  keepData = false,
  passkeyOnly = false,
  demoAccounts = noDemoAccounts,
  onSignedIn,
  onEnrolmentNeeded,
}: SignInStepsProps) {
  const { t } = useTranslation("auth");
  const { api } = useServices();
  const resetIdentity = useResetIdentity();
  const refreshIdentity = useRefreshIdentity();
  const [step, setStep] = useState<Step>(passkeyOnly ? "passkey" : "password");
  const [moved, setMoved] = useState(false);
  const [failure, setFailure] = useState<Failure>();
  const [message, setMessage] = useState<StepMessage>();

  const clear = () => {
    setFailure(undefined);
    setMessage(undefined);
  };

  const goTo = (next: Step) => {
    clear();
    setMoved(true);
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
      const passkeyMessage = passkeyMessageOf(error);
      if (passkeyMessage === undefined) {
        setFailure(failureFromError(error));
      } else {
        setMessage(passkeyMessage);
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
          focus={moved}
          demoAccounts={demoAccounts}
          onSubmit={(values) => settle(api.POST("/auth/sign-in", { body: values }))}
          onPasskey={passkeysSupported() ? () => goTo("passkey") : undefined}
        />
      )}
      {step === "authenticator" && (
        <>
          <CodeStep
            focus={moved}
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
            focus={moved}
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
          <PasskeyStep focus={moved} onUse={confirmWithPasskey} />
          {!passkeyOnly && startAgain}
        </>
      )}
    </Stack>
  );
}

function PasswordStep({
  fixedName,
  focus,
  demoAccounts,
  onSubmit,
  onPasskey,
}: {
  fixedName: string | undefined;
  focus: boolean;
  demoAccounts: readonly DemoAccount[];
  onSubmit: (values: PasswordForm) => Promise<void>;
  onPasskey: (() => void) | undefined;
}) {
  const { t } = useTranslation("auth");
  const [showPassword, setShowPassword] = useState(false);
  const {
    register,
    handleSubmit,
    resetField,
    setFocus,
    setValue,
    formState: { errors, isSubmitting },
  } = useForm<PasswordForm>({
    resolver: zodResolver(passwordForm),
    defaultValues: { signInName: fixedName ?? "", password: "" },
  });
  const name = register("signInName");
  const password = register("password");

  useEffect(() => {
    if (focus) {
      setFocus(fixedName === undefined ? "signInName" : "password");
    }
  }, [focus, fixedName, setFocus]);

  const submit = handleSubmit(async (values) => {
    await onSubmit(values);
    resetField("password");
  });

  const signInAs = (account: DemoAccount) => {
    setValue("signInName", account.signInName);
    setValue("password", account.password);
    void submit();
  };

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
        <Button
          variant="outlined"
          startIcon={<Fingerprint />}
          disabled={isSubmitting}
          onClick={onPasskey}
          fullWidth
        >
          {t("reauth.usePasskey")}
        </Button>
      )}
      {demoAccounts.length > 0 && (
        <DemoSignIn accounts={demoAccounts} disabled={isSubmitting} onPick={signInAs} />
      )}
    </Stack>
  );
}

function CodeStep({
  focus,
  title,
  label,
  numeric,
  onSubmit,
}: {
  focus: boolean;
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
    const value = numeric ? authenticatorCode(typed) : typed.trim();
    if (value === undefined || value.length === 0) {
      setError("code", { type: "required" }, { shouldFocus: true });
      return;
    }

    await onSubmit(value);
    resetField("code");
  });

  return (
    <Stack component="form" noValidate spacing={2.5} onSubmit={(event) => void submit(event)}>
      <StepHeading focus={focus}>{title}</StepHeading>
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

function PasskeyStep({ focus, onUse }: { focus: boolean; onUse: () => Promise<void> }) {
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
      <StepHeading focus={focus}>{t("steps.passkeyTitle")}</StepHeading>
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
