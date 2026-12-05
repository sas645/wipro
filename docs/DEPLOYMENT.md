# Deploying CourierTrack to Azure

Everything in Azure is described in code (`infra/`), and every release goes through one pipeline
(`.github/workflows/cd.yml`). You need an Azure subscription and the Azure CLI.

## What gets created

| Resource | Why |
| --- | --- |
| Container Registry (shared) | Holds the five Docker images. Apps pull with managed identity (AcrPull), no admin password. |
| App Service plan + 5 Linux container apps | `web`, `gateway`, `shipment`, `tracking`, `notification` |
| Function App | `StaleShipmentSweeper` (timer) and the Durable reschedule workflow (Service Bus queue trigger) |
| Azure SQL, 4 databases | One per service: the MVC app, Shipments, Tracking and Notification each own their data |
| Service Bus (Standard) | Topic `parcel-events` with subscriptions `tracking` and `notification`; queue `delivery-failed` |
| Azure Cache for Redis | Tracking read cache |
| Storage account | Proof-of-delivery photos (private container) and Durable Functions state |
| Key Vault (RBAC) | Every secret: JWT signing key, internal API key, storage key, Redis, Service Bus, SQL connection strings |
| App Configuration | Shared settings (`CourierTrack:*`) and feature flags `ProofOfDeliveryPhoto`, `UseMicroservices` |
| API Management (Consumption) | Public face of the gateway: subscription key, rate limit, header cleanup |

### How secrets reach the code

1. The Bicep deployment writes secrets straight into Key Vault. They are never printed, committed or stored in GitHub.
2. Each app has a system-assigned managed identity with **Key Vault Secrets User** on that one vault.
3. At startup `AddKeyVaultIfConfigured()` loads the vault with `DefaultAzureCredential`. Secret `Storage--ConnectionString` becomes `Storage:ConnectionString`, which switches proof-of-delivery photos from local disk to Blob storage.
4. Per-service SQL connection strings are App Service Key Vault references (`@Microsoft.KeyVault(...)`) because two services use the same setting name for different databases.

### Feature flag

`ProofOfDeliveryPhoto` lives in App Configuration. The web app refreshes flags every 30 seconds, so switching it
in the portal shows or hides the photo field on the agent's delivery form without a redeploy. Dev starts with it on, Prod off.

## One-time setup

```powershell
az login
./scripts/provision.ps1 -AcrName <unique-registry-name> -PublisherEmail <your-email>
```

Then connect GitHub to Azure with OIDC (no client secret stored anywhere):

```powershell
az ad app create --display-name couriertrack-github
# Add a federated credential for repo:sas645/wipro:ref:refs/heads/main and :environment:dev / :environment:prod,
# then give the app's service principal Contributor on the three resource groups and AcrPush on the registry.
```

Set these **repository variables** (Settings → Secrets and variables → Actions → Variables):

| Variable | Value |
| --- | --- |
| `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID` | From the app registration above |
| `ACR_NAME` | Registry name |
| `RG_DEV`, `RG_PROD` | `rg-couriertrack-dev`, `rg-couriertrack-prod` |
| `APP_PREFIX_DEV`, `APP_PREFIX_PROD` | Printed by `provision.ps1` |

Finally protect `main` and add the approval gate:

```powershell
./scripts/branch-protection.ps1 -Repo sas645/wipro
```

## The pipeline

```
pull request ──► CI: restore → build → 31 tests            (required check, blocks merge if red)

merge to main ─► CD: build + test ─► docker build ×5 ─► push to ACR (tag = commit SHA)
                     ─► deploy Dev ─► smoke test /health
                     ─► waits for approval (environment "prod")
                     ─► deploy Prod ─► smoke test /health
```

Images are tagged with the commit SHA, so Prod always runs exactly what was tested in Dev.
