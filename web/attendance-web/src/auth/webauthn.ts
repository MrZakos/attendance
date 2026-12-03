export type PasskeyResponse = RegistrationResponseJSON | AuthenticationResponseJSON;

export class PasskeyUnavailable extends Error {
  constructor() {
    super("This browser cannot use passkeys.");
    this.name = "PasskeyUnavailable";
  }
}

export class PasskeyExists extends Error {
  constructor() {
    super("This device already holds one of the account's passkeys.");
    this.name = "PasskeyExists";
  }
}

export class PasskeyCancelled extends Error {
  constructor() {
    super("The passkey was not used.");
    this.name = "PasskeyCancelled";
  }
}

export function passkeysSupported(): boolean {
  return (
    typeof window.PublicKeyCredential === "function" &&
    typeof window.PublicKeyCredential.parseRequestOptionsFromJSON === "function" &&
    typeof window.PublicKeyCredential.parseCreationOptionsFromJSON === "function"
  );
}

function hasChallenge(value: unknown): value is { challenge: string } {
  return (
    typeof value === "object" &&
    value !== null &&
    "challenge" in value &&
    typeof value.challenge === "string"
  );
}

function isRequestOptions(value: unknown): value is PublicKeyCredentialRequestOptionsJSON {
  return hasChallenge(value);
}

function isCreationOptions(value: unknown): value is PublicKeyCredentialCreationOptionsJSON {
  return hasChallenge(value) && "rp" in value && "user" in value;
}

async function asked(ask: () => Promise<Credential | null>): Promise<PasskeyResponse> {
  try {
    const credential = await ask();
    if (!(credential instanceof PublicKeyCredential)) {
      throw new PasskeyCancelled();
    }

    return credential.toJSON();
  } catch (error) {
    if (error instanceof PasskeyCancelled) {
      throw error;
    }

    if (error instanceof DOMException) {
      if (error.name === "NotAllowedError" || error.name === "AbortError") {
        throw new PasskeyCancelled();
      }

      if (error.name === "InvalidStateError") {
        throw new PasskeyExists();
      }
    }

    throw new PasskeyUnavailable();
  }
}

export function signWithPasskey(options: unknown): Promise<PasskeyResponse> {
  if (!passkeysSupported() || !isRequestOptions(options)) {
    return Promise.reject(new PasskeyUnavailable());
  }

  const publicKey = PublicKeyCredential.parseRequestOptionsFromJSON(options);
  return asked(() => navigator.credentials.get({ publicKey }));
}

export function createPasskey(options: unknown): Promise<PasskeyResponse> {
  if (!passkeysSupported() || !isCreationOptions(options)) {
    return Promise.reject(new PasskeyUnavailable());
  }

  const publicKey = PublicKeyCredential.parseCreationOptionsFromJSON(options);
  return asked(() => navigator.credentials.create({ publicKey }));
}
