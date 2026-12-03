# Backlog

Work deferred on purpose, with the decision that deferred it. Items leave this file when a slice picks them up or a decision drops them. Plan folders under `.plans/` are not committed, so anything a future slice must know lives here.

## Trips (recorded 2026-11-19, updated 2026-11-27)

- **Show when the contract in force differs from a trip's snapshot.** A trip keeps the rate and the night band it was priced with; the back office must see on the trip when the contract in force today for that day says something different (a correction, a vehicle rate changed or removed, the night band changed). Asked by Michele at the grilling of the pricing engine on 2026-11-20; at the grilling of the back-office trip list (2026-11-27) Michele moved it after the December demo, with the corrections of a trip (RF-07, US-10) and an explicit recalculation (PRD §5.9): until then the trip's detail shows only the rate it was saved with.
- **A trip registered by the back office for a driver.** PRD §3.4 gives the registration to drivers only. Raised at the grilling of the driver trip on 2026-11-23: it chooses the driver, shows the amount and is audited, so it is a function of its own. At the grilling of the back-office trip list (2026-11-27) Michele moved it after the December demo, with the corrections of a trip.

- **Planning of trips by the back office.** A trip can exist before it starts (a planned trip: vehicle, customer and locations, without a day), decided at the grilling of 2026-11-24. The same state can carry a planning: the back office adds planned trips for a driver, with the day they are meant for, and the driver finds them on the home and starts them. What it needs beyond what exists: who may add a trip for a driver, a planned day (left out on purpose while the driver alone plans: it would be a forecast), and what happens to a planned trip not done on its day. Noted by Michele on 2026-11-24; not analysed.

## Daily summary (recorded 2026-11-30)

- **The daily summary is skipped until Priamus says what it is.** The seventh slice of the roadmap was opened on 2026-11-30 and skipped by Michele at its first question: the PRD (US-16, §7.2, RF-13 to RF-14bis) says how the system treats the summary, not what the photographed sheet is nor what the customer uses it for. A contract can still require it (`RequiredDocument.DailySummary`) and an ended trip still saves it among its required documents; nothing collects it, shows it or raises an anomaly for it. To ask Priamus at the December demo: what the sheet is and who signs it; whether it is one per driver and day even with several customers that require it, or one per customer; whether the free text of the PRD is used; whether the day is the calendar day or an operating day with a cut hour for night shifts; whether the threshold hour of the notice and the cut-off are wanted. Starting proposals, none decided: the calendar day of the trip, due when a trip of the day requires it, no threshold, made of its files with no text, shown in the trip's drawer.

## Attachments (recorded 2026-11-28)

- **Recovering and purging removed attachments.** A removed attachment keeps its row and its file (RNF-10). A way for the back office to recover one, and a job that deletes for good the files removed more than N days ago, are left out of the trip-attachments slice (grilling of 2026-11-28).
- **Antivirus scan of attachments.** The trip-attachments slice accepts JPEG and PDF recognised by their first bytes, but a valid malicious PDF would still reach the back office. Before production: scan each file with ClamAV (a separate service, spoken to over its own simple protocol, no library) before it is stored. Decided by Michele at the grilling of 2026-11-28; the risk until then is a PDF opened in the browser's isolated viewer.

## Registry — vehicle rates (recorded 2026-11-20)

- **The rule "a vehicle rate only on a tractor or a standalone vehicle" has an unguarded window.** It is enforced by two check-then-save handlers on different aggregates: the contract writes refuse a trailer (`ContractVehicleRateChecks`), the vehicle update refuses turning into a trailer a vehicle with a vehicle rate (`UpdateVehicleHandler`, `Registry.Vehicle.HasVehicleRates`). A contract save and a type change on the same vehicle at the same moment can both pass and leave a vehicle rate on a trailer. Accepted by Michele on 2026-11-20: in a small back office the case is practically impossible, and the pricing engine would never use such a rate (a trailer never leads a trip). Closing it would need a lock on the vehicle during contract writes or a database trigger.
- **Idea: vehicle rates for hired vehicles.** A vehicle taken on hire could carry a rate of its own in a contract, through the same vehicle rates. Not analysed: whether hired vehicles live in the vehicle registry, and with what type and status, is open (idea from Michele on 2026-11-20, during the QA of the vehicle rates).

## Persistence — to analyse (recorded 2026-11-23)

- **EF Core warns about a query that loads more than one collection.** Seen by Michele in the host log on 2026-11-23: `Compiling a query which loads related collections for more than one collection navigation … no 'QuerySplittingBehavior' has been configured` (`RelationalEventId.MultipleCollectionIncludeWarning`), so the query runs as a single query and may be slow. The query is not identified yet. Not verified: a contract has owned its vehicle rates and its location rates as two collections since the location-rates slice, which would fit. To analyse: find the query (`ConfigureWarnings(w => w.Throw(RelationalEventId.MultipleCollectionIncludeWarning))` in a test run), then decide between `AsSplitQuery` on that query and a default `QuerySplittingBehavior`.

## Identity — code written before the current rules (recorded 2026-11-15)

The Identity module was built in May 2026, before the rules in `docs/context.md` and the appendices took their current form. It was brought in line on 2026-11-15 (original error preserved by `DomainException`, internal handlers, nominal policies, error codes and routes prefixed by the module, enums by name, camelCase query names in OpenAPI, Italian messages, cross-slice sweeps). What is left:

- **Tests build one host per test** instead of one per class (`appendices/testing.md`, "End-to-end tests"). Each endpoint test class calls `ApiFactory.Create` inside the test; moving to a class-level host needs the per-scope re-pointing of the `DbContext` that a shared host requires.
- **Endpoint tests parse `errorCode` by hand** instead of `ShouldBeProblemAsync`.
- **`PostgresFixture` is registered per collection** (`IdentityIntegrationTestsCollection`, `RegistryIntegrationTestsCollection`), so each collection starts its own container. It migrates every module's schema into one template; making it a single assembly-level fixture shared by all test projects is what remains.
- **No sweep compares each endpoint's `ProducesProblem` with what its handler can return.** The declared statuses were checked by hand on 2026-11-15.
- **`IClock` has no `Today`.** Needed by the first slice that reasons on calendar dates in the business time zone (trip execution date, daily summary).
- **Italian texts of `IdentityMessages.resx`** were written with the alignment, not reviewed with the customer.
- **Audit payloads of domain events are serialized as the event's raw shape**: enums as numbers (`"role": 3`) and value objects as objects (`"userId": {"value": "…"}`), while the hand-written payloads use names and plain values (`{"username": "admin"}`). Found by the QA of the local-run slice on 2026-11-15; to align with "enums by name" when something first reads the audit log, deciding what happens to the rows already written.

## Audit logs — retention (recorded 2026-11-16)

- **The audit mechanism is copied, not shared.** Identity and Registry each hold their own `AuditLogEntry`, its configuration, the serializer options and the `AuditInterceptor` loop (decided 2026-11-16, vehicle registry slice). When Operations needs it, promote the module-independent pieces to a shared persistence library (SharedKernel cannot reference EF Core) and keep only the event mapping in each module.

- **Nothing is ever deleted from the `audit_log` tables.** Decided on 2026-11-16: retention per category of event, enforced by a daily job that deletes in batches the rows older than their category's duration (durations in configuration), decided in an ADR and built as a slice of its own. Starting proposal, durations to confirm with Priamus and its advisor: access and session events (login, failed login, revocation) 12 months, for GDPR storage limitation; changes to master data and users as long as the data they explain; changes to trips and anomaly resolutions as long as the trips, which are billing records. Until then nothing is deleted.

## Identity — deferred by the local-run and bootstrap slice (recorded 2026-11-15)

- **Change-password endpoint.** The first administrator's password comes from configuration and nothing in the API can change it; needed before any real use.
- **A disabled user's access token** is accepted by every endpoint but `me` until it expires, at most one hour (ADR 0005); rejecting it on every endpoint would cost a database read per request.

## Documentation

- **`docs/appendices/audit-rules.md`** still ends with the report format of the removed `architecture-guardian` agent ("Output format", "Summary", "Violations"). The rules above it are the checklist `ai-code-review` reads; the tail can go.
- **`docs/appendices/persistence.md`** keeps its long form (it describes a schema designed for the domain, which has no shorter equivalent); only its links and its list of read-side rules were aligned.
