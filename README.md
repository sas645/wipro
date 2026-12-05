# CourierTrack

Parcel booking and tracking for a courier network: customers book and track shipments, hub staff scan
parcels as they move, delivery agents record attempts, and admins watch the whole network.

Built with ASP.NET Core 10 (MVC + Web API), EF Core 10 on SQL Server, Ocelot, Azure Service Bus, Redis,
Azure Functions, Bicep, GitHub Actions and an MCP server used by a Microsoft Foundry agent.

[![CI](https://github.com/sas645/wipro/actions/workflows/ci.yml/badge.svg)](https://github.com/sas645/wipro/actions/workflows/ci.yml)

## Architecture

```mermaid
flowchart LR
    subgraph Clients
        B[Browser]
        AG[Foundry agent]
        PM[API consumers / Postman]
    end

    B --> WEB["CourierTrack.Web<br/>MVC + Razor"]
    WEB --> DB1[("SQL: CourierTrack<br/>view, proc, function, trigger")]
    WEB -->|public tracking| GW

    AG -->|MCP| MCP[MCP server]
    MCP --> GW
    PM --> APIM["API Management<br/>subscription key"]
    APIM --> GW["Ocelot gateway<br/>JWT, rate limit"]

    GW --> SHIP[Shipment API]
    GW --> TRK[Tracking API]
    GW --> NOT[Notification API]

    SHIP --> DB2[(Shipments DB)]
    TRK --> DB3[(Tracking DB)]
    TRK --> REDIS[(Redis)]
    NOT --> DB4[(Notification DB)]

    SHIP -- ParcelScanned --> SB{{"Service Bus<br/>topic parcel-events"}}
    SB --> TRK
    SB --> NOT
    SHIP -- DeliveryFailed --> Q{{queue delivery-failed}}
    Q --> FN["Azure Functions<br/>Durable reschedule workflow<br/>+ timer sweep"]
    FN --> SHIP

    KV[(Key Vault)] -.managed identity.- WEB & SHIP & TRK & NOT & FN
    AC[(App Configuration<br/>feature flags)] -.- WEB
```

**The core flow.** A hub scan in the Shipment service publishes a `ParcelScanned` event. Tracking updates its
read model and refreshes Redis; Notification composes the customer message. If a delivery fails, a Durable
Function waits up to 48 hours for the customer to reschedule, otherwise it returns the parcel to the sender.

## Repository layout

```
src/
  CourierTrack.Domain           entities, enums, business rules (no dependencies)
  CourierTrack.Application      services, pricing strategies, repository interfaces
  CourierTrack.Infrastructure   EF Core, migrations, SQL objects, repositories, storage
  CourierTrack.Web              MVC app (Razor, tag helpers, filters, Ajax)
  Services/Shipment.Api         bookings, scans, delivery attempts, JWT issuer
  Services/Tracking.Api         tracking read model + Redis cache
  Services/Notification.Api     customer notifications
  Gateway/CourierTrack.Gateway  Ocelot API gateway
  Functions/CourierTrack.Functions   timer + Durable Functions
  Mcp/CourierTrack.McpServer    MCP tools for AI agents
  BuildingBlocks/CourierTrack.Shared  event contracts, JWT, Service Bus, Redis helpers
agent/CourierTrack.Agent        Microsoft Foundry agent (RAG + MCP)
tests/CourierTrack.Tests        31 xUnit tests for the service layer
infra/                          Bicep for every Azure resource
docs/                           deployment, AI agent, responsible AI, knowledge base, Postman
```

## Run it locally

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and SQL Server. SQL Server Express with
Windows authentication works as-is (`.\SQLEXPRESS`); for anything else change `ConnectionStrings` in
`appsettings.Development.json`. Databases are created, migrated and seeded on first start.

**Just the web app** (M1):

```powershell
dotnet run --project src/CourierTrack.Web
```

Open http://localhost:5080.

**The microservices** (M2), each in its own terminal:

```powershell
dotnet run --project src/Services/Shipment.Api
```

```powershell
dotnet run --project src/Services/Tracking.Api
```

```powershell
dotnet run --project src/Services/Notification.Api
```

```powershell
dotnet run --project src/Gateway/CourierTrack.Gateway
```

```powershell
dotnet run --project src/Mcp/CourierTrack.McpServer
```

Or everything in containers (SQL Server, Redis, all services):

```powershell
docker compose up --build
```

| Service | Local URL |
| --- | --- |
| Web app | http://localhost:5080 (compose: 8080) |
| Gateway | http://localhost:5000 |
| Shipment / Tracking / Notification | http://localhost:5101 / 5102 / 5103 (OpenAPI at `/openapi/v1.json`) |
| MCP server | http://localhost:5200/mcp |

Locally the services pass events over HTTP instead of Service Bus and use an in-memory cache instead of
Redis. Setting `ServiceBus:ConnectionString` or `Redis:ConnectionString` switches to the real thing with no
code change.

### Demo accounts

All use the password `Courier@123` (seeded test data, development only).

| Role | Email |
| --- | --- |
| Customer | customer@couriertrack.dev, vikram@couriertrack.dev |
| Hub staff | hub@couriertrack.dev (Bengaluru), hub.delhi@couriertrack.dev |
| Delivery agent | agent@couriertrack.dev (Delhi), agent.blr@couriertrack.dev |
| Admin | admin@couriertrack.dev |

### Tests

```powershell
dotnet test
```

### API collection

Import `docs/postman/CourierTrack.postman_collection.json`. It signs in, stores the token, books a shipment,
scans it and tracks it through the gateway.

## How each requirement is met

### M1: MVC application

| Requirement | Where |
| --- | --- |
| MVC, Razor, layout, partials, tag helpers | `Views/Shared/_Layout.cshtml`, `_ShipmentRows`, `_TrackingResult`; custom tag helpers `<barcode>`, `<status-pill>`, `<icon>` in `TagHelpers/` |
| 5+ entities, one-to-many and many-to-many | Shipment, Parcel, Hub, ScanEvent, Route, DeliveryAttempt, AppUser; Route and Hub are many-to-many through `RouteStop` |
| EF Core code first, migrations, SQL Server | `Infrastructure/Data/Migrations` |
| Repository + service layer, SOLID, DI | Generic `Repository<T>`, unit of work, services in `Application/Services`; pricing uses the Strategy pattern |
| Validation | Data annotations on client and server; custom `[BookableDate]` with a client adapter; `IValidatableObject` on the booking form; `[Remote]` pincode and email checks |
| Routing | Attribute routes on `TrackController`; conventional routes `shipments/{awb}` and `book`; custom `awb` route constraint |
| State | Cookie authentication and Session (recently tracked AWBs) |
| Action filter | `LogActionFilter`, `DomainExceptionFilter` |
| Ajax | Live tracking lookup, live price quote, hub scan console, inventory filter |
| SQL objects | View `vw_FailedDeliveryReport`, procedure `usp_GetShipmentTimeline`, function `fn_ChargeableWeight`, trigger `trg_Shipments_StatusAudit`, indexes on search columns |
| C# features | Generics (repository, CSV), LINQ, delegates and events (`IShipmentEvents.StatusChanged`), exception handling, CSV file I/O (hub import/export, failed-delivery report) |
| Tests | 31 xUnit tests in `tests/CourierTrack.Tests` |
| Project: weight-based pricing, hub scans, Ajax tracking by AWB, failed-delivery report | `PricingService`, Hub scan console, `/track`, Admin → Failed deliveries |

### M2: Microservices

| Requirement | Where |
| --- | --- |
| 3+ Web APIs, database per service | Shipment, Tracking, Notification, each with its own database |
| Ocelot gateway, MVC consumes it | `Gateway/`; the web app's tracking page reads through the gateway when `UseMicroservices` is on |
| JWT with 3+ roles | Customer, HubStaff, DeliveryAgent, Admin; policies in `Shared/ServiceDefaults.cs` |
| Input validation, output encoding, secure headers | Data annotations and AWB checks, Razor encoding, CSP and security headers middleware |
| Service Bus async event | `ParcelScanned` on topic `parcel-events` → Tracking and Notification |
| Redis | Tracking read cache (cache-aside, refreshed on every event) |
| Azure Function + Durable | `StaleShipmentSweeper` (timer) and `RescheduleOrchestrator` (Durable, Service Bus trigger) |
| Docker, ACR, App Service | A Dockerfile per service, `docker-compose.yml`, images pushed to ACR by CD |
| APIM, Postman | `infra/main.bicep` (API, operations, policy), `docs/postman` |
| Project: ParcelScanned updates tracking and notifies; Redis caches status | As above |

### M3: DevOps

| Requirement | Where |
| --- | --- |
| Branch protection, feature branches, PRs | `scripts/branch-protection.ps1`, `.github/CODEOWNERS`, PR template; each milestone was built on its own `feature/*` branch |
| CI/CD | `.github/workflows/ci.yml` and `cd.yml`: build → test → Docker build → ACR → Dev → approval → Prod |
| Key Vault + managed identity | `infra/main.bicep`; apps load secrets with `DefaultAzureCredential` |
| App Configuration, feature flag | `ProofOfDeliveryPhoto` and `UseMicroservices`; shared `CourierTrack:*` settings |
| Project: photo feature flag, storage key in Key Vault | Agent delivery form shows the photo field only when the flag is on; `Storage--ConnectionString` lives in Key Vault |

Details: [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md).

### M4: AI

| Requirement | Where |
| --- | --- |
| RAG agent on project documents | Foundry agent with file search over `docs/knowledge-base` |
| 2+ REST endpoints as an MCP server | `track_parcel`, `list_my_shipments`, `reschedule_delivery` in `src/Mcp` |
| Foundry agent using the MCP tools | `agent/CourierTrack.Agent` |
| Responsible-AI note | [docs/RESPONSIBLE_AI.md](docs/RESPONSIBLE_AI.md) |
| Copilot use | [docs/COPILOT_USAGE.md](docs/COPILOT_USAGE.md) |
| Project: "Where is my parcel?" and reschedule | Both run through the MCP tools; rescheduling needs the customer's approval |

Details: [docs/AI-AGENT.md](docs/AI-AGENT.md).

## What runs where

Everything in M1 and M2 runs on a laptop and was tested end to end. The Azure parts (Key Vault, App
Configuration, Service Bus, APIM, App Service, the Foundry agent) are fully described in `infra/` and the
workflows, and need an Azure subscription to deploy; the code switches to them through configuration only.
