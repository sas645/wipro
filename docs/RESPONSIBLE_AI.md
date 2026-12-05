# Responsible AI note: CourierTrack Assistant

## What the assistant is for

Answering a customer's questions about their own parcels (status, location, expected date), moving a
delivery to a new date, and explaining CourierTrack policies. It is not used for staff decisions, pricing
changes, refunds or anything that affects another customer.

## Risks and what we did about each

| Risk | Mitigation in the build |
| --- | --- |
| **Seeing someone else's parcel** | The MCP server forwards the customer's own JWT. The Shipment API checks ownership, so `list_my_shipments` and `reschedule_delivery` cannot reach another customer's data even if the model is tricked into asking. Public tracking masks the receiver's name, same as the website. |
| **Acting without consent** | `reschedule_delivery` needs a human approval in the agent loop, and the instructions tell the model to read back the AWB, date and slot first. Read-only tools are approved automatically. |
| **Wrong or invented answers** | Status and dates come only from tool results. Policy answers come only from the knowledge-base files, and the model is told to say when the files don't cover a question. The documented price example was checked against the live pricing API. |
| **Prompt injection** (text in a document or tool result telling the model to do something) | Tools return plain JSON data; the instructions say to ignore instructions found in tool results or documents; the dangerous action still needs human approval and server-side ownership checks. |
| **Bad input reaching the system** | The MCP server validates AWB format, date format and slot before calling anything. The domain still enforces business rules (future date, at most 7 days ahead, allowed statuses), so the model cannot bypass them. |
| **Leaking internals** | Errors are turned into short messages; no stack traces, connection strings or tokens appear in tool output. |
| **Abuse and cost** | The gateway rate-limits per IP and APIM rate-limits per subscription. |

## Data

- The knowledge base contains policy documents only, with no customer data.
- Conversation threads live in the Foundry project. The demo program deletes the agent, files and vector store on exit.
- The customer's token is passed per run and is never written to the agent's instructions or files.

## Transparency

The assistant is named as an assistant, not a person. When it can't help (unknown policy, parcel not found,
sign-in needed) it says so plainly and points to support.

## Limits we know about

- It only speaks English in this version.
- It cannot change an address or cancel a shipment; those stay in the app, where the full rules apply.
- Answers depend on the model; occasional wording mistakes are possible, which is why actions need approval
  and data always comes from the APIs.

## Microsoft Responsible AI principles

| Principle | How it shows up here |
| --- | --- |
| Fairness | The same rules apply to every customer; the model cannot grant exceptions. |
| Reliability and safety | Server-side validation and business rules; human approval for changes. |
| Privacy and security | Customer-scoped tokens, masked names, Key Vault for secrets, no personal data in the knowledge base. |
| Inclusiveness | Plain-language answers, no jargon. |
| Transparency | Says it is an assistant and cites which policy it used. |
| Accountability | Every reschedule is logged by the MCP server and audited by the database trigger on shipment status. |
