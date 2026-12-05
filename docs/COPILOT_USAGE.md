# Using GitHub Copilot on CourierTrack

M4 asks for evidence that Copilot was used. This page lists where Copilot fits in this codebase and what to
capture. Screenshots go in `docs/copilot-evidence/`.

## Where Copilot helps in this project

| Task | How to use Copilot | What to capture |
| --- | --- | --- |
| Unit tests | Open `PricingService.cs`, ask Copilot Chat: "/tests for the volumetric weight rule". Review the result against `PricingServiceTests.cs` | Chat prompt + generated test + the test passing |
| Explaining code | Select `TrackingProjector.LoadOrRepairAsync` and ask "/explain" | The explanation |
| SQL objects | In `SqlObjects.cs`, ask "write a function that returns the chargeable weight of a parcel" and compare with `fn_ChargeableWeight` | Suggestion vs final code |
| Pull request summaries | On a GitHub PR, use "Copilot: summarize" | The PR description |
| Code review | Request Copilot as a reviewer on a PR | Review comments and what you changed |
| MCP in agent mode | Add `http://localhost:5200/mcp` as an MCP server in VS Code, then ask Copilot Chat "where is parcel CT…" | Copilot calling `track_parcel` |

## Ground rule

Copilot output is a draft: read it, run it and test it before keeping it. The PR template has a checkbox for
this. Never paste secrets into a prompt.
