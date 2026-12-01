# Threat model

STRIDE review of the agreed design (specification sections 3 to 5), made in Phase 0. Each mitigation names the phase that builds it; Phase 8 re-checks every row before go-live.

## Assets

- Attendance records: the basis of salaries.
- Employee accounts and their roles.
- The boundary between companies.
- The audit log.
- Secrets: SQL credentials, the Redis connection string, the data protection key ring, authenticator keys and the operator activation code.

## Trust boundaries

1. Browser to the gateway (the internet), then the gateway to the API (internal).
2. API to the external time sources (the internet).
3. API and worker to SQL Server.
4. Worker to the provided Redis instance in Azure East US (the internet, without TLS).
5. Platform operator to the operator endpoints.

## Threats and mitigations

| STRIDE | Threat | Mitigation | Phase |
| --- | --- | --- | --- |
| Spoofing | An employee clocks in for a colleague | Personal accounts only; MFA for managers and admins; session cookie bound to the person | P3 |
| Spoofing | Password guessing or credential stuffing | Lockout after 5 failures for 15 minutes; failed second steps count, and a correct password does not reset them; 60 anonymous sign-in calls a minute per IPv4 address or IPv6 /64; 12 to 128 characters, none of the 10,000 most common passwords; PBKDF2 with 210,000 iterations | P3, P8 |
| Spoofing | Session fixation or a stolen cookie | Sessions on the server; sign-out kills a copied cookie at once; every sign-in and every first enrolment issue a new session key and end the old one; HttpOnly, SameSite=Strict, `__Host-` and Secure outside Development; 12 hours idle, 7 days at most | P3 |
| Spoofing | Getting past the second factor | MFA is the default policy; a password-only session may only enrol a first factor within 10 minutes; a TOTP step works once and only if saving it succeeds; recovery codes stored with a salted PBKDF2 hash, each works once; sensitive changes need a fresh two-step sign-in | P3 |
| Spoofing | A replayed or borrowed passkey assertion | User verification required; each challenge works once, since its cookie is cleared and the account records it; origins checked against an exact list; request options name no account; removing a passkey needs a fresh two-step sign-in and cannot remove the last factor | P3 |
| Spoofing | A stolen device keeps its session after its factor is removed | Enrolling or removing a second factor rotates the security stamp and ends every session of the person at once; an admin's authenticator reset does the same | P3, P5 |
| Spoofing | A leaked password, a passkey, an old activation code or a half-done sign-in outlives a password reset | The reset replaces the password with a random hash nobody knows, deletes every passkey, clears any lockout, revokes earlier codes, deletes every session and rotates the security stamp; ASP.NET Core 11 refuses a two-step cookie with an old stamp; every factor change checks the session's stamp, so a sign-in that raced the reset cannot add a factor; the new code is shown once (`no-store`) and never stored or audited in plain text. Residual: a sign-in racing the reset keeps a session until the next stamp check (1 minute) | P5 |
| Spoofing | Anyone with the README signs in to a deployment as a demo account, including the demo platform operator | Owner decision for the demo proof of concept. The demo is on until `demo-accounts=false`, which deactivates the four accounts, ends their sessions and suspends Demo AG; the real operator never has public credentials. Residual: while it is on, the demo operator can create, suspend and resume any company and invite an admin into any company whose admin has not activated, and switching off suspends every company the platform audit records it as creating, but not admins it invited into other companies. So the demo never runs where real companies live, and real customers start on a fresh database with the demo off | P5, P9 |
| Spoofing | Someone who knows a person's password talks an admin into resetting the person's authenticator | Only a company admin of that company can reset; the reset ends every session and is audited; an admin in doubt resets the password first and then the second factor, so only the person handed the new code can sign in. Residual: relies on the admin checking who is asking | P5 |
| Elevation of privilege | A stolen or unattended admin session resets an employee's password or authenticator to take over the account | Both resets need the admin's two-step sign-in within the last 10 minutes and a current security stamp (owner 2026-12-01); both are audited | P5 |
| Denial of service | Oversized or endless passkey registrations fill the shared database | `/auth` bodies capped at 64 KB, credential JSON at 16 KB, at most 10 passkeys per person | P3 |
| Spoofing | Cross-site request forgery | Antiforgery header on every POST, PUT, PATCH and DELETE, including JSON calls; SameSite=Strict cookies | P3 |
| Information disclosure | Finding out which accounts exist | Unknown name, wrong password, an account without a password and locked account give the same answer after the same hashing work; activation answers the same for every failure. Residual: a known account costs one more database write, so response times differ slightly. Accepted at ASVS level 2 | P3 |
| Elevation of privilege | The operator keeps a hidden admin account in a customer's company | One admin invitation pending per company, none once an admin is activated, and a new invitation cancels the pending one; invitations and activations take the same company lock; operator actions are audited on the platform and in the company | P3 |
| Elevation of privilege | An admin links an employee to another company's account, or re-codes someone else's account | The company comes from the session only; employee rows must point to an account of the same company (foreign key); adding an employee again gives a new code only to a not-yet-activated employee account of that company, and the password reset only to an employee of the admin's own company, found through its employee rows | P4, P5 |
| Information disclosure | Activation codes kept in storage or caches | A code is shown once, with `Cache-Control: no-store`. It is never audited, and never stored in plaintext: adding an employee keeps no idempotency record | P4 |
| Elevation of privilege | A bug moves an account to another company | `AspNetUsers.TenantId` is left out of updates and the app role is denied UPDATE on it | P3 |
| Spoofing | A forged or stale time-source answer | HTTPS only; zone, IANA offset and local-against-UTC checks; cached answers rejected; 2-minute window against the server clock; a second, independent provider (time.now, then time.foo) | P1 |
| Tampering | A name or personnel number with a line break or a direction override that changes how a list, an audit entry or a later export reads | Every name and personnel number goes through `PlainText`, which refuses control characters, line and paragraph separators, and direction overrides and isolates | P5 |
| Tampering | An employee sends their own clock time | The clock endpoints take no body and the contract shows none; a time sent anyway is ignored (end-to-end test) | P4 |
| Tampering | A retried or doubled clock request records twice | `Idempotency-Key` on every clock action; the answer commits with the writes and replays byte for byte; a key used for another action gets 422; SQL allows one open shift per employee | P4 |
| Repudiation | "The system lost my clock-in" while no time source answered | The refusal is audited with its receipt time, marked as not an attendance time, and the same key can be retried | P4 |
| Tampering | A manager rewrites history | Corrections need a reason and keep the original; clock events are insert-only for the app's database user | P2, P5 |
| Tampering | A record changes after payroll | Month lock; reopening needs an admin and a reason | P6 |
| Repudiation | "I never changed that" | Append-only audit log with actor, time and correlation id; a company change commits with its audit event; sign-ins, failures with their lockout state, activations and enrolments are audited, and attempts on unknown accounts are logged | P3, P5 |
| Information disclosure | Company A reads company B's data | Company taken from the session only; EF Core filter plus SQL Server row-level security on every company table and on the companies table, its session value set read-only on every connection open, no silent reconnects and serial plans (`MAXDOP` 1); 404 for foreign ids; cross-company tests on every endpoint | P2 |
| Tampering | The API's database user changes the schema or the evidence | The API connects as `attendance_api`: no schema rights, insert-only on clock and audit events; only the migrator connects as owner | P2 |
| Information disclosure | Secrets leak through the repository or logs | User secrets and deployment secrets only; gitleaks in CI; logs carry ids, not names | P0 |
| Information disclosure | A database copy is enough to forge sessions or read authenticator keys | The data protection key ring sits in the same database today. Key Vault wraps it, and authenticator keys are then stored protected | P9 |
| Information disclosure | Redis traffic read in transit | Redis holds lock keys only, no personal data; the connection has no TLS today, so its password can be read on the path; rotate it and enable TLS or replace the instance before go-live | P0 (checked), P9 |
| Denial of service | A time source is down, slow or rate-limiting | Two providers, 1.5 s timeouts, provider health that rests a failing or rate-limited provider and still asks it last; refuse with a retry message | P1 |
| Denial of service | A client or a botnet floods the system | The gateway limits each client address (IPv4, or IPv6 /64) with a token bucket and caps requests in flight and body size, before anything reaches the API; the API is not published | P5 |
| Denial of service | One address holds every request slot with slow uploads | At most 50 requests in flight per address, a 30 s request timeout, a minimum upload rate, a body-size cap that also stops chunked bodies | P5 |
| Spoofing | A client forges `X-Forwarded-For` to escape the per-address limits | The gateway reads forwarded headers only from its configured ingress and replaces them with what it saw; the API trusts them only from the configured gateway network (loopback in Development); Aspire's trust-everyone switch is off | P5 |
| Denial of service | One company floods the API | Clock actions limited per user (30 a minute) and per company (1,200 a minute), configurable, with 429 and `Retry-After`; the other business endpoints are reviewed in the load tests | P4, P8 |
| Denial of service | Someone keeps an account locked out | Lockout lasts 15 minutes; the operator's sign-in name is not the default in production | P9 |
| Denial of service | An office behind one address hits the sign-in limit | 60 a minute per address by default, configurable; load-tested for the morning rush | P8 |
| Elevation of privilege | An employee calls manager or admin endpoints | Role policies at the endpoint and resource checks in the handler; operator endpoints in their own group | P3 |
| Elevation of privilege | An admin names another company's employee as a manager, or adds someone to another company's team | Ids are looked up in the session's company only (query filter plus row-level security); composite foreign keys keep team links and members inside one company; another company's id answers 404 like a missing one, and `CrossCompanyTests` fails when the contract gains an id without a cross-company check | P5 |
| Elevation of privilege | A new manager works without a second factor, or a removed one keeps manager rights | Every managers request, refused or not, sets the Manager role of every account in the company from the team links, under the company lock and without stopping for a client disconnect once the links are saved; MFA is the default policy, and `mfa_required` is recomputed at every security-stamp check. Residual: an open session sees the change within 1 minute, and a failure between the links and the roles lasts until the next managers request | P5 |
| Elevation of privilege | A deactivated employee keeps access | Deactivation deletes the person's sessions at once, refuses sign-in (account inactive), stops clocking (employee inactive), flags an open shift and removes manager links and the Manager role, all under the company lock. Residual: a sign-in racing the deactivation keeps its session until the next security-stamp check (1 minute); a clock-in racing it can open a shift that the Phase 5e sweep flags | P5 |
| Denial of service | A huge or endless CSV import | 1 MiB at the gateway and the API, at most 500 rows, strict UTF-8; the parser keeps no blank rows and stops reading just past 500 rows; the import route has its own 3-minute gateway limit, below the 240 s of the Container Apps ingress, and 500 rows take under 30 s in CI | P5 |
| Tampering | CSV formula injection: a display name such as `=HYPERLINK(...)` imported now and exported to a spreadsheet later | The import stores names as text. The Phase 6 export must neutralise cells that start with `=`, `+`, `-` or `@` | P6 |
| Elevation of privilege | SQL injection | EF Core parameterised queries; least-privilege database users | P2 |
