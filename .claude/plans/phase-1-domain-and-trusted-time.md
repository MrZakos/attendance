<!-- Approved by the owner in Claude Code plan mode on 2026-11-30. Copied unchanged except for redacted references to another private repository. -->

# Phase 1 - Domain rules and trusted time

## Context

Phase 0 is merged (https://github.com/MrZakos/attendance/pull/1, commit `4033729`), and you approved starting Phase 1 on 2026-11-30.

Phase 1 is defined in section 7 of the spec (https://claude.ai/artifact/2Bn8VRswC8dcU11gqaxbWB). It covers:
- the shift and employee rules, with strongly typed ids;
- work dates and DST arithmetic with NodaTime;
- the time-source client, with validation, failover and metrics;
- a fake time source for tests.

Its gate:
- unit tests cover every business rule and every DST case;
- the live provider contract test passes.

It ends as one pull request. There is still no database, no endpoint, and nothing wired into the hosts; those come in Phases 2 and 4.

**What changed since the first draft:**
- **Fallback provider.** You replaced Azure Maps with **time.foo** on 2026-11-30. It is free, needs no key, and answered in 35 to 54 ms when probed today, returning Zurich time with its offset plus UTC to the millisecond, never cached. Its limit is 120 requests a minute per IP. The order is time.now first, then time.foo.
- **Review fixes.** An independent review of the first draft found nine problems, all fixed below. The one item deferred is sharing a single provider call among concurrent requests, which waits for the Phase 8 load test as the spec says.

## Design choices, named before code

1. **Outcomes are C# 15 closed record hierarchies.** A closed abstract record has one sealed record per case. The compiler knows every case, so a `switch` is checked for completeness with no `default` value.
   - Unions are the fallback. Their default value holds `null`, which an exhaustive-looking switch turns into an exception at runtime.
   - A compile spike first confirms the syntax and that the analyzers accept it. Each type gets its own file, because analyzer MA0048 requires it.
2. **Storage-friendly domain shape:**
   - Entities keep `DateTimeOffset` (the Zurich wall time with its offset as received), `DateOnly` and `TimeSpan`, so EF Core 11 maps them in Phase 2 without converters.
   - NodaTime 3.3.7 does the arithmetic inside the methods: instants, the IANA rules, `MapLocal`.
   - `Shift.Open` takes its `ShiftId` from outside. Row versions become shadow properties in Phase 2.
   - The work date has one function, which corrections reuse in Phase 5.
3. **Shift lifecycle, the missing clock-out rules in full:**
   - The limit (default 14 h) is measured as elapsed time, and "open longer than the limit" means strictly longer.
   - A flagged shift does not block the next clock-in. Phase 2's unique index covers `Status = Open` only.
   - A clock-out whose time is within the limit closes the shift, even if the sweep flagged it a moment earlier.
   - A clock-out past the limit is refused with "exceeded limit": the shift stays flagged, with no end time, for a manager to fix.
   - The clock-out must be strictly after the clock-in. Inactive employees cannot clock. In Phase 4 the handlers check both before calling any time provider.
4. **Validation and failover live in Application (`TrustedClock`).** Providers are tried in order (time.now, then time.foo), and a reading is accepted only if:
   - its zone is the requested one;
   - its offset equals the IANA offset at that instant;
   - its local time and its UTC time name the same instant, compared to the second because time.foo's local time has no milliseconds;
   - the response was not served from a cache: requests send `Cache-Control: no-cache`, and an `Age` header above 0 rejects the answer;
   - it lies within 2 minutes of the server clock at the midpoint of the request.

   If the primary fails only the 2-minute check, the next provider is asked. Two providers that agree within 5 seconds are accepted, because the external time wins, and a skew metric (with its sign) raises an alert.
5. **Provider health, not HTTP circuit breakers:**
   - A shared record in Application, timed by `TimeProvider`, rests a provider for 30 seconds after 3 failures in a row. Invalid answers count as failures.
   - An HTTP 429 from time.foo rests it at once, for the `Retry-After` period.
   - Resting providers are tried last, never skipped entirely, so a refusal only happens after every provider was asked.
   - Each call has a 1.5-second timeout. The caller's own cancellation is rethrown, never counted against the provider.
   - Outcomes: answered, failed, timed out, rate-limited, rejected (with reason), skipped.
6. **HTTP clients:**
   - The time sources are singletons that create a named client per call through `IHttpClientFactory`. Each provider has its own name.
   - The resilience handler from the service defaults, which would retry GETs for up to 30 seconds, is removed from these clients with `RemoveAllResilienceHandlers`. That API is marked experimental (EXTEXP0001), so the warning is switched off for the registration file only in `.editorconfig` and recorded in CLAUDE.md.
7. **Live contract tests** call both real providers. Neither needs a key.
   - They are skipped unless `ATTENDANCE_LIVE_TESTS=1` (xUnit v3 `SkipUnless`, which exists in 4.0.3).
   - A nightly workflow runs them, and they never block a pull request.

## Files (representative)

**`src/Attendance.Domain`** (adds NodaTime 3.3.7):
- `Identity/TenantId.cs`, `EmployeeId.cs`, `ShiftId.cs`: records over `Guid`.
- `Time/ClockTime.cs`: a `DateTimeOffset` plus its source.
- `Time/WorkDates.cs`
- `Time/ReportingPeriod.cs`
- `Time/ManualTimeResolver.cs`, with its outcome records, one per file.
- `Shifts/Shift.cs` and `ShiftStatus.cs`, with the outcome records (closed, not open, not after clock-in, exceeded limit, flagged) in their own files.
- `Employees/Employee.cs` and `EmployeeStatus.cs`

**`src/Attendance.Application`** (adds the logging abstractions 11.0.0):
- `TimeSources/ITimeSource.cs`, `TimeReading.cs` (the evidence: provider, local time with offset, UTC instant, round trip, raw body), and the outcome hierarchy `TimeSourceResult`.
- `TimeSources/TrustedClock.cs`, `TrustedTime.cs`, `TrustedClockOptions.cs`, `TimeSourceHealth.cs` and `TimeSourceMetrics.cs` (meter `Attendance.TimeSources`).

**`src/Attendance.Infrastructure`** (adds Http.Resilience 11.0.1 and Options.ConfigurationExtensions 11.0.0):
- `TimeSources/TimeNowSource.cs`, which calls `GET https://time.now/developer/api/timezone/{zone}` and reads `datetime`, `utc_datetime` and `timezone`.
- `TimeSources/TimeFooSource.cs`, which calls `GET https://time.foo/api/v1/now?format=iso&tz={zone}` and reads `ok`, `utc`, `tz`, `value` and `offset`, and turns a 429 into "rate-limited" with its `Retry-After`.
- `TimeSources/TimeSourceJsonContext.cs` (source-generated JSON, binding only the checked fields, keeping the raw body as evidence), `TimeSourceOptions.cs`, and `TimeSourceRegistration.cs` (`AddTimeSources`, with base URLs and order from configuration, checked at startup).

**Other changes:**
- `src/Attendance.ServiceDefaults/ServiceDefaultsExtensions.cs`: adds `.AddMeter("Attendance.*")`.
- `.editorconfig` (EXTEXP0001 off for the registration file only), `CLAUDE.md`, `Directory.Packages.props`, `Attendance.slnx`.
- `.github/workflows/live-time-sources.yml`: nightly and on demand.
- `docs/threat-model.md`: the forged-answer and outage rows name time.now and time.foo.

## Tests

All on xUnit v3 and Shouldly 4.3.0. Assertions check the concrete outcome type.

**`tests/Attendance.Domain.Tests`**
- Shift rules: open; close; close twice; clock-out not after clock-in; exactly 14 h is still within the limit, one second more is flagged; a flagged shift closed within the limit; a clock-out past the limit refused; inactive employee.
- DST, 2026 and 2027: 7 h and 9 h night shifts; clock-in 02:50 CEST and clock-out 02:10 CET on 2026-10-25 counts 20 min, and the reverse is refused; the 14 h limit across both changes; the repeated hour needs CET or CEST; the skipped hour is rejected; CET given for a July time is rejected.
- Work dates and periods: a night shift from 2026-10-31 to 11-01 counts in October; October 2026 is 745 h, March 2026 743 h, November 2026 720 h.

**`tests/Attendance.Application.Tests`** (TimeProvider.Testing 11.0.1, Diagnostics.Testing 11.0.1), covering `TrustedClock`:
- The primary answers.
- A primary that fails, times out, is rate-limited or gives an invalid answer hands over to the fallback.
- On 2026-10-25, 02:30+02:00 and 02:30+01:00 are both accepted.
- On 2026-03-29, 03:00+02:00 is accepted and 02:30+01:00 rejected.
- Local and UTC times that disagree are rejected, and so is a cached answer (`Age` header).
- A reading more than 2 minutes off is rejected, unless two providers agree.
- A provider rests after 3 failures and is retried after 30 s; a 429 rests it for its `Retry-After`; when every provider is resting, one is still asked.
- When every provider fails, no time is returned.
- Caller cancellation is rethrown, never counted.
- Metrics are recorded per provider and outcome.

**`tests/Attendance.Infrastructure.Tests`** (stub HTTP handler, no network):
- Parses a time.now winter body (captured today, with the client IP replaced by the documentation address 203.0.113.10), a time.now summer (CEST) body, and time.foo winter and summer bodies.
- An HTTP 502, malformed JSON, `"ok": false` or a timeout becomes a failure; a 429 becomes rate-limited with its `Retry-After`.
- A registration test, run with the service defaults' resilience handler applied first, proves a time-source call is made once, with no retries.
- Also holds the live contract tests for both providers.

**`tests/Attendance.Architecture.Tests`:** one more rule: Domain references only NodaTime outside the base library.

## Steps

1. Branch `phase-1-domain-and-time` from `main`, then the closed-hierarchy compile spike.
2. Domain types and tests, written test-first.
3. Application: `TrustedClock`, health and metrics, with tests.
4. Infrastructure: the two adapters, registration, tests and the live tests.
5. Service defaults meter, `.editorconfig`, CLAUDE.md, architecture rule, nightly workflow, threat model.
6. Full Release build with 0 warnings, all tests, then the live tests once locally against time.now and time.foo.
7. Spec and page updates:
   - D1's fallback is now time.foo: the decision log, section 3's provider table and flow drawing, and the architecture drawing.
   - Provider health replaces the retry (section 8).
   - The new acceptance checks (section 3).
   - The missing clock-out rules (section 1).
   - The summary page's D1 answer and its parts list.
8. Commit, push, open pull request #2, merge when CI is green, report.

## Verification

- `dotnet build -c Release --no-incremental`: 0 warnings, 0 errors.
- `dotnet test --solution Attendance.slnx -c Release`: unit, architecture and end-to-end tests pass, with the live tests reported as skipped.
- With `ATTENDANCE_LIVE_TESTS=1`, both time.now and time.foo pass against the real services.
- CI is green on the pull request.

## Not in Phase 1

- Database, migrations and row-level security come in Phase 2; endpoints and wiring the time sources into the API come in Phase 4.
- Sharing one provider call among concurrent requests comes in Phase 8, only if the load test needs it.
- The time.now attribution link lands with the React About screen in Phase 7.
