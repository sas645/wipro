# CourierTrack: how I built it

This is my walkthrough of the project, from reading the brief to the last commit. It is written the way
I would explain it in the presentation.

---

## 1. Reading the requirements

I had two documents: the common milestones (M1 to M4) that every project must meet, and my project brief,
CourierTrack. Before writing any code I put them side by side and turned them into one checklist.

The first thing I noticed was that **the project brief is the story and the milestones are the technology**.
So instead of building "an MVC app" and then "some microservices", I asked one question for every
technical requirement: *what does a courier company actually need this for?*

| Milestone asks for | What it means for a courier |
| --- | --- |
| An Ajax feature | Type an AWB number and see the parcel's journey without reloading |
| A stored procedure, view, trigger | Shipment timeline, failed-delivery report, an audit trail of every status change |
| A business event on Service Bus | A hub scan (`ParcelScanned`) that tracking and notifications both react to |
| Redis | The public tracking page, the most-read page in any courier business |
| A Durable Function | "Customer has 48 hours to reschedule, otherwise return the parcel" |
| A feature flag | Proof-of-delivery photo, which can be switched on without a redeploy |
| An AI agent with MCP | "Where is my parcel?" and "deliver it on Saturday instead" |

Every feature in the app exists because the business needs it, not just to tick a box. That is what kept
the project coherent.

### The users and what each one needs

- **Customer**: get a price, book, track, reschedule a failed delivery.
- **Hub staff**: scan parcels in and out of their hub, see what is waiting at their hub.
- **Delivery agent**: see today's deliveries, mark delivered (with a photo) or failed (with a reason).
- **Admin**: see the whole network, the failed-delivery report, and manage hubs.

---

## 2. Planning

I come from Spring Boot, React and Node, and I was new to .NET. So I planned in a way that let me reuse what
I already know about design, and learn the .NET specifics as I went.

### Decisions I made up front

1. **Clean layering, the same idea as a Spring Boot project with proper packages.**
   - `Domain`: entities and business rules only. No database, no web. (Like plain Java entity classes with logic.)
   - `Application`: services and interfaces. (Like `@Service` classes depending on repository interfaces.)
   - `Infrastructure`: EF Core, SQL, file storage. (Like the JPA repositories and config.)
   - `Web`: controllers and views. (Like `@Controller` + Thymeleaf.)

   The rule is that dependencies only point inwards. The domain knows nothing about the database, so the
   business rules can be tested without one.

2. **Put rules inside the entity, not scattered in controllers.** For example, `Shipment.RecordAttempt()`
   is the only place that knows "after 3 failed attempts the parcel goes back to the sender".
   Anything that changes a shipment has to go through these methods, so a rule can't be skipped.

3. **Build the monolith first, then split it.** M1 is one MVC app. For M2 I reused the same Domain,
   Application and Infrastructure projects inside the Shipment service instead of rewriting them. That
   only works because of decision 1.

4. **Everything must run on a laptop without Azure**, and switch to Azure through configuration only.
   Service Bus, Redis, Key Vault, App Configuration and Blob storage all have a local fallback behind the
   same interface.

5. **Design the UI around the subject, not a template** (more on this below).

### Mapping .NET to what I already knew

| .NET | What I compared it to |
| --- | --- |
| ASP.NET Core MVC | Spring MVC |
| Razor views (`.cshtml`) | Thymeleaf / JSX templates |
| Tag helpers | Custom JSX components, but rendered on the server |
| EF Core + migrations | JPA/Hibernate + Flyway |
| `DbContext` | `EntityManager`, and it already is a unit of work |
| Dependency injection in `Program.cs` | `@Bean` configuration |
| Action filters | Spring interceptors / Express middleware for one controller |
| `appsettings.json` | `application.yml` |
| LINQ | Java Streams |
| `async`/`await` | Same idea as in Node |
| xUnit | JUnit |

This table saved me a lot of time: most of the work was "how do I do X in .NET", not "what is X".

---

## 3. Where I started and the first steps

**Step 0: tools.** My machine had no .NET SDK. I installed .NET 10, the current LTS (supported until
November 2028), instead of .NET 8, whose support ended in November 2026.

**Step 1: the skeleton.** One solution with the four layers and a test project, plus shared build settings
(`Directory.Build.props`) so every project uses the same framework and package versions.

**Step 2: the domain.** I wrote the entities first, before any screen:

- `Shipment` (the booking, with its AWB number) has many `Parcel`s.
- Each `Parcel` has many `ScanEvent`s (every time a hub scans it).
- A `Shipment` has many `DeliveryAttempt`s.
- `Hub` and `Route` are **many-to-many** through `RouteStop`, which also stores the stop order. A route
  visits many hubs, and a hub is on many routes.

**Step 3: the AWB number.** `CT` + 9 digits + a check digit (mod 7). The check digit means a typo is
caught immediately, before we even query the database. Real courier AWBs work the same way.

**Step 4: pricing**, because booking depends on it. This is where I used the **Strategy pattern**: Standard,
Express and Same Day are separate classes implementing `IPricingStrategy`. Adding a new service level means
adding a class, not editing a `switch`, which is the Open/Closed principle.

The price itself follows how couriers actually charge:
- chargeable weight = the higher of actual weight and volumetric weight (L × W × H ÷ 5000)
- rounded up to 0.5 kg slabs
- a zone from the distance between hubs (Local, Regional, Metro, National)
- 12% fuel surcharge, optional 1.5% insurance (minimum ₹50), 18% GST

---

## 4. How each feature was added

### M1: the MVC application

**Database.** EF Core code-first: I wrote the C# classes and the configuration, and EF generated the
migration. Indexes go on what people search by: AWB (unique), status, receiver phone, hub code.

**SQL objects.** These are also created by a migration, so a new database gets them automatically:
- `vw_FailedDeliveryReport`: the failed-delivery report (the project asks for it explicitly).
- `usp_GetShipmentTimeline`: a stored procedure returning a parcel's full history.
- `fn_ChargeableWeight`: a function with the same weight rule as the C# code.
- `trg_Shipments_StatusAudit`: a trigger that writes every status change into a history table, so there
  is an audit trail even if someone updates the table directly.

**Repository and service layer.** A generic `Repository<T>` for the common operations, specific
repositories for queries like "shipments at this hub", and services on top. Controllers only call services.

**Validation, at every level the brief asks for:**
- Data annotations (`[Required]`, `[Range]`, phone and pincode patterns), checked in the browser and on the server.
- A custom attribute, `[BookableDate]`: pickup must be today or within the next 14 days. It also works
  in the browser through a small JavaScript adapter.
- `IValidatableObject` on the booking form: rules that need several fields at once. Sender and receiver
  phone must differ, insurance needs a declared value of at least ₹500, Same Day needs both pincodes in the
  same city, 1 to 10 parcels, and at most 150 kg in total.
- `[Remote]` validation: the pincode field asks the server "do we serve this pincode?" while you type.

**Routing.** Attribute routes on the tracking controller (`/track`, `/track/{awb}`, and a short `/t/{awb}`
for SMS links), conventional routes like `/shipments/{awb}` and `/book`, and a custom **route constraint**
`{awb:awb}` that rejects a malformed AWB before the controller runs.

**State.** Cookie authentication for sign-in, and Session to remember the last AWBs you tracked.

**Filters.** `LogActionFilter` logs every action with its timing; `DomainExceptionFilter` turns a broken
business rule into a friendly message instead of an error page.

**Ajax.** Four places: tracking by AWB, live price quote while booking, the hub scan console, and the hub
inventory filter. All Ajax POSTs send the anti-forgery token.

**C# features.** Generics (repository, CSV writer), LINQ everywhere, delegates and events
(`IShipmentEvents.StatusChanged` fires whenever a shipment changes status), exception handling with my own
`DomainException`, and file I/O: hubs can be exported and imported as CSV, and the failed-delivery report
downloads as CSV. The CSV writer protects against formula injection (a cell starting with `=` is escaped).

**Tests.** 31 xUnit tests on the service layer: pricing slabs and zones, volumetric weight, AWB check
digit, booking, the state machine (you can't deliver a cancelled parcel), three attempts then return, and
reschedule limits. They run against an in-memory database, so they need no SQL Server.

### The UI

The brief asked for something that looks professionally designed, not a template. So I designed it around
the courier world itself:

- **The look comes from a shipping label.** The landing page shows a real waybill: a barcode that is a
  valid ITF barcode of the AWB, which redraws live as you type an AWB number.
- **Colours from the sorting floor:** a cool grey canvas, ink-dark text, postal blue for actions, and the
  safety yellow used on sorting-centre equipment as the one accent.
- **Typography:** Archivo for everything, and IBM Plex Mono only for AWB numbers, because codes should be
  easy to read digit by digit.
- **Motion with a purpose:** an animated route line on the hero, the tracking timeline revealing step by
  step, a flash when a parcel is scanned and a shake when a scan is rejected, and numbers counting up on
  the dashboard. All of it switches off when the user has "reduce motion" turned on.
- **No emojis and no icon fonts:** every icon is a hand-drawn SVG in one sprite.

### M2: microservices

**Three services, each with its own database.**
- **Shipment**: bookings, scans, attempts, and it issues the JWT. It reuses the M1 Domain and Application layers.
- **Tracking**: a read model built only from events, cached in Redis.
- **Notification**: turns events into customer messages and stores them.

**The business event.** When a hub scans a parcel, Shipment publishes `ParcelScanned` to the Service Bus
topic `parcel-events`. Tracking and Notification each have their own subscription. Shipment doesn't know
or care who is listening, so I can add another listener later without touching it.

Each event has a unique `EventId`, and both consumers ignore an event they have already processed.
Service Bus can deliver a message more than once, so this matters.

**Redis.** The tracking endpoint uses cache-aside: read from Redis, and if it isn't there, load it and
store it for 10 minutes. When a new event arrives, Tracking removes the cached entry so the next read is
fresh. A customer never sees a stale status.

**Ocelot gateway.** One public address on port 5000. It checks the JWT, applies a rate limit per IP
(stricter on the sign-in endpoint to slow down password guessing) and routes to the right service.

**JWT with four roles.** Customer, HubStaff, DeliveryAgent, Admin. A customer calling the scan endpoint
gets 403; no token gets 401.

**Security.** Input validation on every request, Razor encoding on output, and secure headers (Content-Security-Policy,
Strict-Transport-Security, Referrer-Policy, no framing) on every response. The internal endpoints that services call
each other on need a shared internal key.

**Azure Functions.**
- `StaleShipmentSweeper` (timer): every hour, finds parcels with no movement for 48 hours.
- `RescheduleOrchestrator` (Durable): starts when a delivery fails, sends the customer a reschedule link,
  then waits for either the customer's reschedule or a 48-hour timer. Whichever comes first wins. If the
  timer wins, the parcel is returned to the sender. Durable Functions keep that 48-hour wait without a
  server sitting idle.

**Docker.** A Dockerfile per service, and `docker compose up` runs the whole system with SQL Server and Redis.

**APIM and Postman.** API Management sits in front of the gateway with a subscription key and a rate-limit
policy. The Postman collection signs in, saves the token, books, scans and tracks.

### M3: DevOps

- **Git workflow:** each milestone on its own feature branch (`feature/m1-…` to `feature/m4-…`), merged
  into `main` through a pull request. `main` is protected: a PR needs one approval and a green CI check.
- **CI** runs on every pull request: restore, build, 31 tests.
- **CD** runs on every merge to `main`: build, test, build five Docker images, push them to Azure Container
  Registry tagged with the commit ID, deploy to Dev, smoke test, then **wait for my approval**, then deploy
  the same images to Prod. Prod always runs exactly what was tested in Dev.
- **No secrets anywhere in the repo or in GitHub.** GitHub signs in to Azure with OIDC (no stored password).
  Every secret lives in **Key Vault**, and each app reads it with its own **managed identity**.
- **App Configuration** holds shared settings and the feature flags. Turning `ProofOfDeliveryPhoto` on or
  off in the portal shows or hides the photo field on the agent's screen within 30 seconds, with no redeploy.
- **Infrastructure as code:** every Azure resource (App Service, SQL, Service Bus, Redis, Storage, Key
  Vault, App Configuration, APIM, Functions, and the role assignments) is in Bicep, so Dev and Prod are
  created the same way.

### M4: AI

- **MCP server** with three tools: `track_parcel`, `list_my_shipments`, `reschedule_delivery`. They call
  the same REST APIs through the gateway.
- **The important design choice:** the MCP server has no password or key of its own. It passes on the
  customer's own token. So even if someone tricks the AI, it can only see and change that customer's parcels.
  The Shipment API enforces that, not the AI.
- **Foundry agent** that uses the MCP tools for live data and **file search** over four policy documents
  (pricing, failed delivery and rescheduling, prohibited items, FAQ) for questions like "why was I charged a
  fuel surcharge?".
- **Human in the loop:** tracking runs straight away, but a reschedule only happens after a person approves it.
- **Responsible AI note** covering privacy, consent, wrong answers, prompt injection and limits.

---

## 5. Problems I hit and how I solved them

| Problem | What I did |
| --- | --- |
| No .NET SDK on my machine, and .NET 8 is already out of support | Installed .NET 10 LTS |
| Docker Desktop wouldn't start, and there was no LocalDB | Installed SQL Server Express and used Windows authentication; kept Docker Compose for the containerised setup |
| Razor treats `<text>` as its own tag, which broke the SVG labels on the hero map | Wrote those SVG elements out as raw strings |
| A test failed randomly: two scans with the same timestamp came back in a different order | Ordered by time and then by ID, so the order is always the same |
| The live price quote returned 400 | Forms with a hand-written `action` don't get the anti-forgery token automatically; I enabled it explicitly on those forms |
| The OpenAPI source generator failed to build (CS9137) | Added its namespace to `InterceptorsNamespaces` in the shared build settings |
| Ocelot's built-in rate limiter returned 503 for every request without a client ID header | Removed it and used ASP.NET Core's own rate limiter in the gateway, partitioned by IP |
| Ocelot answered 404 for `/` and `/health` | Handled those two paths before Ocelot in the pipeline |
| Parcels created before the services existed never reached the Tracking database, so the AI couldn't find them | Added **read-repair**: if Tracking has never seen an AWB, it asks Shipment for that parcel's history and replays it. Event IDs are derived from the source rows, so replaying twice changes nothing |
| Two services use the same setting name (`ConnectionStrings:CourierDb`) for different databases, so one shared Key Vault secret wouldn't work | Per-service connection strings are App Service Key Vault references; shared secrets are loaded directly |
| My GitHub account only had read access to the team repo | Asked the repo owner for write access before pushing |

---

## 6. How this differs from the usual approach, and why it is better

| Usual student project | CourierTrack |
| --- | --- |
| Controllers full of logic | Rules live in the domain entities; controllers stay thin |
| One big `switch` for pricing | Strategy pattern; add a service level without editing existing code |
| Microservices rewritten from scratch | The Shipment service reuses the M1 layers, which proves the layering works |
| Services calling each other directly | An event that two services react to independently, and handling duplicates safely |
| Cache that can show old data | The cache entry is removed on every event, so tracking is never stale |
| Secrets in `appsettings.json` | Key Vault and managed identity; nothing secret in the repo or in GitHub |
| Deploy straight to production | Same image goes Dev → approval → Prod |
| AI with an admin key that can do anything | AI acts with the customer's own token, validated inputs, human approval for changes |
| Generic dashboard template | A design language taken from shipping labels and sorting centres |
| Works only with Azure | Runs fully on a laptop; Azure is switched on by configuration |

---

## 7. Demo script (about 8 minutes)

1. **Landing page.** Type an AWB and the barcode redraws. Point out that there are no emojis or template
   parts; the design is taken from a waybill.
2. **Track** a parcel (Ajax). Show the timeline and the masked receiver name.
3. **Sign in as the customer** and book a shipment. Change the weight and watch the price update live; try
   a past pickup date to show validation.
4. **Sign in as hub staff** and scan that parcel in. Show the scan flash; scan a wrong AWB to show the rejection.
5. **Track it again**: the new scan is there.
6. **Sign in as the delivery agent**: mark one parcel failed with a reason.
7. **Sign in as admin**: dashboard, failed-delivery report (the SQL view), download CSV, open a timeline
   (the stored procedure).
8. **Microservices:** run the Postman collection through the gateway; show 401 without a token and 403
   with the wrong role.
9. **AI:** run `scripts/mcp-smoke.ps1` to show the three tools working, including the two refusals.
10. **DevOps:** show the GitHub branches, a pull request with its CI check, and the CD workflow file.

## 8. Questions I expect

**Why one database per service?** So each service can change its own schema and scale on its own. Tracking
only needs a small, read-optimised table; Shipment needs the full model.

**What if Service Bus delivers the same message twice?** Each event has an `EventId`; consumers store it
and skip duplicates.

**What if Tracking is down when a scan happens?** The message waits in its Service Bus subscription and is
processed when Tracking is back. If something was missed entirely, read-repair rebuilds that parcel.

**Why Durable Functions for the 48-hour wait?** A normal function would have to poll or run for 48 hours.
A Durable orchestration sleeps and costs nothing while it waits, and survives restarts.

**How does the app get secrets in Azure?** Each app has a managed identity with read access to Key Vault.
No password is stored anywhere.

**Could the AI reschedule someone else's parcel?** No. It uses the signed-in customer's token, and the
Shipment API checks ownership on every request. The AI can't override that.

**Why .NET 10 and not 8?** It is the current long-term support release; .NET 8 support ended in November 2026.
