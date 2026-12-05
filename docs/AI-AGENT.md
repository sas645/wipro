# CourierTrack Assistant (M4)

A customer asks "Where is my parcel?" or "Can it come on Saturday evening instead?" in plain language.
The assistant looks up live data through CourierTrack's own APIs and answers policy questions from the
company's documents.

```mermaid
flowchart LR
    C[Customer] -->|question| A["Foundry agent<br/>CourierTrack Assistant"]
    A -->|file search| KB[("Knowledge base<br/>docs/knowledge-base")]
    A -->|MCP tools<br/>+ customer JWT| M[CourierTrack MCP server]
    M -->|REST| G[Ocelot gateway]
    G --> T[Tracking API]
    G --> S[Shipment API]
```

## The pieces

| Piece | Where | What it does |
| --- | --- | --- |
| MCP server | `src/Mcp/CourierTrack.McpServer` | Exposes three REST endpoints as MCP tools over Streamable HTTP at `/mcp` |
| Foundry agent | `agent/CourierTrack.Agent` | Creates the agent with the MCP tools and file search, then chats in the console |
| Knowledge base | `docs/knowledge-base/*.md` | Pricing, delivery times, failed delivery and rescheduling rules, prohibited items, FAQ |

### MCP tools

| Tool | REST call | Sign-in |
| --- | --- | --- |
| `track_parcel(awb)` | `GET /tracking/{awb}` | Not needed, same as the public tracking page |
| `list_my_shipments()` | `GET /shipments/mine` | Customer token |
| `reschedule_delivery(awb, date, slot)` | `POST /shipments/{awb}/reschedule` | Customer token |

The MCP server has no credentials of its own. It forwards the caller's `Authorization: Bearer` header to the
gateway, so the agent can only do what the signed-in customer could do in the app. Inputs are validated
before any call (AWB format, date format, slot name; the Tracking API also checks the AWB check digit), and every tool returns
`{ ok, data }` or `{ ok: false, error }` with a plain message the model can repeat.

## Run it locally

Start the services, gateway and MCP server (each in its own terminal, or use `docker compose up`):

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

Check the tools without any AI, exactly as an agent would call them:

```powershell
./scripts/mcp-smoke.ps1
```

Expected output: three tools listed, the customer's shipments, a tracked parcel, a successful reschedule,
and two refusals (an invalid AWB and a date 30 days ahead).

You can also add `http://localhost:5200/mcp` as an MCP server in VS Code (GitHub Copilot agent mode) and ask
Copilot Chat "where is parcel CT…".

## Run the Foundry agent

You need a Microsoft Foundry project with a chat model deployed (for example `gpt-4.1-mini`), and the MCP
server reachable over public HTTPS. Either deploy it (the `mcp` app in `infra/main.bicep`, output `mcpUrl`)
or expose your local one with a dev tunnel:

```powershell
devtunnel host -p 5200 --allow-anonymous
```

Then:

```powershell
az login
$env:FOUNDRY_PROJECT_ENDPOINT = "https://<resource>.services.ai.azure.com/api/projects/<project>"
$env:FOUNDRY_MODEL = "gpt-4.1-mini"
$env:COURIERTRACK_MCP_URL = "https://<tunnel-or-app>/mcp"
$env:COURIERTRACK_EMAIL = "customer@couriertrack.dev"
$env:COURIERTRACK_PASSWORD = "Courier@123"
dotnet run --project agent/CourierTrack.Agent
```

Try:

- "Where are my parcels?"
- "What's happening with the Hyderabad one?"
- "Can it come on Saturday evening instead?" (the console asks you to approve the reschedule)
- "Why was I charged a fuel surcharge?" (answered from the pricing document)
- "Can I send a power bank?" (answered from the prohibited-items document)

The program deletes the agent, vector store and uploaded files when you exit.

## Notes

- The agent uses `Azure.AI.Agents.Persistent` 1.2.0-beta.10, because MCP tool support is only in the
  preview package. The code compiles in CI. Running it needs a Foundry project, which needs an Azure subscription.
- The responsible-AI decisions behind this design are in [RESPONSIBLE_AI.md](RESPONSIBLE_AI.md).
