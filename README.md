# Nexus Manufacturing real-time processing system

An ASP.NET Core MVC operations dashboard and a four-function Azure Functions pipeline for the CLDV7112 practicum brief. The app targets .NET 10. Development uses SQLite and local file uploads; Azure deployment uses Azure SQL Database, Blob Storage, Table Storage, Queue Storage, App Service, Azure Functions, Application Insights, and Azure Monitor autoscale.

## Project map

- `src/Nexus.Web` — MVC dashboard, cookie login/roles, image intake, telemetry API, and Azure Storage/SQL integration.
- `src/Nexus.Functions` — exactly four isolated-worker functions: Blob trigger, HTTP GET, HTTP POST, and Queue trigger.
- `infra/main.bicep` — Azure resources, app settings, SQL/storage setup, Application Insights, and CPU-based App Service autoscale (1–3 instances).
- `loadtest/nexus.js` — k6 traffic script for dashboard and telemetry ingestion.
- `docs/Submission.md` and `docs/Submission.docx` — practicum answers, architecture, evidence checklist, and deployment fields.

## Run locally

Prerequisites: .NET 10 SDK. In a terminal at the project root:

```sh
dotnet restore NexusManufacturing.slnx
export DevelopmentDemoPassword='choose-a-strong-local-password'
dotnet run --project src/Nexus.Web
```

Open the HTTPS URL printed by `dotnet run`. The local app creates `nexus-local.db` and, when `DevelopmentDemoPassword` is configured, seeds three development accounts:

| Username | Role |
|---|---|
| `inspector` | Inspector |
| `qa.manager` | QAManager |
| `admin` | SystemAdmin |

All three development accounts use the configured local password; share it with assessors through a private channel, not the public repository. Image upload saves to `wwwroot/uploads`. Telemetry is sample data until an Azure Storage connection is configured. These demo identities are development-only; production does not seed them. The Bicep deployment bootstraps one administrator from secure parameters.

To run storage triggers locally as well, install Azure Functions Core Tools v4 and Azurite, set `AzureWebJobsStorage` to `UseDevelopmentStorage=true` in `src/Nexus.Functions/local.settings.json`, and provide the same value as `AzureStorage` to the web app. Set a local SQL Server connection for the queue function's `SqlConnectionString`; the SQLite web database cannot be shared with the SQL-triggered worker. `local.settings.json` is ignored by git and must never contain committed secrets.

## Deploy to Azure

Deployment creates billable Azure resources. Review the selected Azure subscription, region, quotas, and estimated cost before running these steps. Azure CLI must be logged in and the subscription selected. Resource names must be globally unique; `prefix` must be 3–10 lowercase alphanumeric characters.

```sh
az account show
az group create --name rg-nexus-practicum --location southafricanorth
az deployment group create \
  --resource-group rg-nexus-practicum \
  --template-file infra/main.bicep \
  --parameters prefix=nexusdemo \
    sqlAdminPassword="$SQL_ADMIN_PASSWORD" \
    telemetryApiKey="$NEXUS_TELEMETRY_KEY" \
    bootstrapAdminPassword="$NEXUS_ADMIN_PASSWORD"
```

Provide the three secrets in your shell before deployment. Use a strong SQL administrator password that avoids semicolons, and retain the telemetry API key and bootstrap admin password securely. The template provisions a Basic SQL database and an S1 Linux App Service plan with CPU scale-out rules; costs vary by region and subscription. The Function App uses Windows Consumption so it can run the .NET 10 isolated worker without the Linux Consumption limitation. SQL allows Azure service connections through the platform firewall rule. Do not open SQL to all public IP addresses.

Publish both applications after the template completes:

```sh
dotnet publish src/Nexus.Web/Nexus.Web.csproj -c Release -o artifacts/web
az webapp deploy --resource-group rg-nexus-practicum --name nexusdemo-nexus-web --src-path artifacts/web --type zip

dotnet publish src/Nexus.Functions/Nexus.Functions.csproj -c Release -o artifacts/functions
cd artifacts/functions && zip -r ../functions.zip . && cd ../..
az functionapp deployment source config-zip --resource-group rg-nexus-practicum --name nexusdemo-nexus-func --src artifacts/functions.zip
```

Use the actual names from deployment outputs if you choose another prefix. EF Core creates the SQL tables on first app start. Check the App Service logs and Function App Monitor before using the live URL. Function endpoints are `GET /api/telemetry` and `POST /api/line-halt`; both require a Function key. MVC telemetry ingestion is `POST /api/telemetry` and requires `X-Nexus-Key` (the secure `NEXUS_TELEMETRY_KEY` parameter).

## Telemetry ingestion example

```sh
curl -X POST "https://nexusdemo-nexus-web.azurewebsites.net/api/telemetry" \
  -H "Content-Type: application/json" \
  -H "X-Nexus-Key: $NEXUS_TELEMETRY_KEY" \
  -d '{"lineId":"LINE-01","metric":"TemperatureC","value":67.4}'
```

## Load test

Install k6 and run the script against the deployed app. Start with a modest load and check subscription limits before increasing virtual users.

```sh
k6 run -e BASE_URL=https://nexusdemo-nexus-web.azurewebsites.net \
  -e TELEMETRY_API_KEY="$NEXUS_TELEMETRY_KEY" loadtest/nexus.js
```

The script uses 30 virtual users for two minutes by default, alternating dashboard GETs and telemetry POSTs. Use Azure Monitor to correlate request volume, CPU, memory, response time, failures, and App Service instance count. Save the k6 summary and Azure Monitor scale history/screenshots into the Word submission. The load script is provided; no load test has been run against a live Azure environment in this workspace.

## Build and submission document

```sh
dotnet build NexusManufacturing.slnx -c Release
pandoc docs/Submission.md -o docs/Submission.docx
```

Before submission, replace every `[ADD ...]` field in the Word document with real deployment URLs and screenshots. Screenshots must come from your Azure portal and running application; they are intentionally not fabricated in this project folder.
