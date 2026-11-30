# Threat model

STRIDE review of the agreed design (specification sections 3 to 5), made in Phase 0. Each mitigation names the phase that builds it; Phase 8 re-checks every row before go-live.

## Assets

- Attendance records: the basis of salaries.
- Employee accounts and their roles.
- The boundary between companies.
- The audit log.
- Secrets: SQL credentials and the Redis connection string.

## Trust boundaries

1. Browser to API (the internet).
2. API to the external time sources (the internet).
3. API and worker to SQL Server.
4. Worker to the provided Redis instance in Azure East US (the internet, without TLS).
5. Platform operator to the operator endpoints.

## Threats and mitigations

| STRIDE | Threat | Mitigation | Phase |
| --- | --- | --- | --- |
| Spoofing | An employee clocks in for a colleague | Personal accounts only; MFA for managers and admins; session cookie bound to the person | P3 |
| Spoofing | A forged or stale time-source answer | HTTPS only; zone, IANA offset and local-against-UTC checks; cached answers rejected; 2-minute window against the server clock; a second, independent provider (time.now, then time.foo) | P1 |
| Tampering | An employee sends their own clock time | The clock API accepts no time from the client | P4 |
| Tampering | A manager rewrites history | Corrections need a reason and keep the original; clock events are insert-only for the app's database user | P2, P5 |
| Tampering | A record changes after payroll | Month lock; reopening needs an admin and a reason | P6 |
| Repudiation | "I never changed that" | Append-only audit log with actor, time and correlation id | P5 |
| Information disclosure | Company A reads company B's data | Company taken from the session only; EF Core filter plus SQL Server row-level security on every company table and on the companies table, its session value set read-only on every connection open, no silent reconnects and serial plans (`MAXDOP` 1); 404 for foreign ids; cross-company tests on every endpoint | P2 |
| Tampering | The API's database user changes the schema or the evidence | The API connects as `attendance_api`: no schema rights, insert-only on clock and audit events; only the migrator connects as owner | P2 |
| Information disclosure | Secrets leak through the repository or logs | User secrets and deployment secrets only; gitleaks in CI; logs carry ids, not names | P0 |
| Information disclosure | Redis traffic read in transit | Redis holds lock keys only, no personal data; the connection has no TLS today, so its password can be read on the path; rotate it and enable TLS or replace the instance before go-live | P0 (checked), P9 |
| Denial of service | A time source is down, slow or rate-limiting | Two providers, 1.5 s timeouts, provider health that rests a failing or rate-limited provider and still asks it last; refuse with a retry message | P1 |
| Denial of service | One company floods the API | Rate limits per user and per company | P4 |
| Elevation of privilege | An employee calls manager or admin endpoints | Role policies at the endpoint and resource checks in the handler; operator endpoints in their own group | P3 |
| Elevation of privilege | SQL injection | EF Core parameterised queries; least-privilege database users | P2 |
