# PocketPay

A local wallet demo built with .NET 10, ASP.NET Core controllers and EF Core SQL Server.
Use synthetic balances only. Wallet creation accepts the initial balance and VIP status directly. There is no authentication.

## Run with Docker Compose

Use Docker Desktop with Linux containers. The stack uses SQL Server 2022 Developer
for local development. Review the SQL Server license before starting the stack,
which sets `ACCEPT_EULA=Y`.

From the repository root in PowerShell, generate local passwords once and start all six services.

```powershell
if (!(Test-Path .env)) {
    "MSSQL_SA_PASSWORD=Pay9!$([guid]::NewGuid().ToString('N'))",
    "GRAFANA_ADMIN_PASSWORD=$([guid]::NewGuid().ToString('N'))" | Set-Content .env
}
docker compose up -d --build
Invoke-RestMethod http://localhost:5080/health
```

Open [Scalar](http://localhost:5080/scalar) or run the example below to generate traffic.
Sign in to [Grafana](http://localhost:3000/d/pocketpay) as `admin` with
`GRAFANA_ADMIN_PASSWORD` from the ignored `.env` file. Keep this file with the
local installation. SQL Server and Grafana initialize credentials on first use
and retain them in Docker volumes. Stop the stack with `docker compose down`.

The API sends ASP.NET Core, .NET runtime and EF Core metrics over OTLP/gRPC to
`collector:4317` every five seconds. [Prometheus](http://localhost:9090/targets)
scrapes `collector:8889` every five seconds. Grafana provisions the Prometheus
data source and PocketPay dashboard from `observability/grafana`. Allow a few
scrapes for rates to appear and send more requests to see changes.

The same OTLP endpoint accepts ASP.NET Core and SQL client spans. The collector
forwards them to Tempo over the internal Docker network. Tempo stores traces
in a local volume with 24-hour retention. After calling a wallet endpoint, wait
about 10 seconds, open [Grafana Explore](http://localhost:3000/explore), select
**Tempo** and run this TraceQL query. Expand a trace to inspect its SQL spans.

```traceql
{ resource.service.name = "PocketPay.Api" }
```

After changing mounted configuration files, restart the affected services with
`docker compose restart collector tempo grafana`.

## Run without Docker Compose

Telemetry export is disabled unless `OTEL_EXPORTER_OTLP_ENDPOINT` is set.

Install the .NET 10 SDK and SQL Server Express LocalDB on Windows.

```powershell
dotnet run --project src/PocketPay.Api --urls http://localhost:5080
```

In Development, open [Scalar](http://localhost:5080/scalar) to explore and call the API.
The [OpenAPI document](http://localhost:5080/openapi/v1.json) is also available in Development.

The API creates the PocketPay database on `(localdb)\MSSQLLocalDB` on first use.
To use another SQL Server, set `ConnectionStrings__PocketPay` to a connection string for a dedicated, empty database before launch. This demo uses EnsureCreated and does not upgrade existing schemas.

## Example

```powershell
$api = "http://localhost:5080/api"
$source = Invoke-RestMethod "$api/wallets" -Method Post -ContentType application/json -Body '{"initialBalance":1010000,"isVip":false}'
$target = Invoke-RestMethod "$api/wallets" -Method Post -ContentType application/json -Body '{"initialBalance":0}'
$body = @{sourceWalletId=$source.id; destinationWalletId=$target.id; amount=1000000} | ConvertTo-Json
Invoke-RestMethod "$api/transfer-fees" -Method Post -ContentType application/json -Body $body
Invoke-RestMethod "$api/transfers" -Method Post -ContentType application/json -Body $body
Invoke-RestMethod "$api/wallets/$($source.id)/balance"
```

Amounts are in tomans with up to two fractional digits. The sender pays 1% rounded to two places (midpoints away from zero), capped at 20,000 tomans. VIP senders pay no fee.
Quotes do not reserve funds. Transfers require distinct wallets, a positive amount and funds for both amount and fee. The example leaves the sender with zero and credits the recipient with 1,000,000.
`GET /health` reports process liveness.

## Tests

```powershell
dotnet test PocketPay.sln --collect "Code Coverage" --settings coverage.runsettings --logger "trx" --results-directory artifacts/test-results/microsoft
```

The test SDK provides the Microsoft Code Coverage collector. Each test project writes a TRX file and a Microsoft coverage XML report under `artifacts/test-results/microsoft/`. The artifacts directory is ignored by Git.

For Cobertura output, replace `--collect "Code Coverage"` with `--collect "Code Coverage;Format=Cobertura"` and use a separate results directory.

Integration tests require the .NET 10 SDK and Docker running Linux containers. They do not require LocalDB.

Testcontainers starts a SQL Server 2025 container for the test class. WebApplicationFactory points the API at the container's PocketPayTest database. The fixture removes the container after the tests. The first run may take longer while Docker downloads the images.

To run only the unit tests without Docker or a database, use `dotnet test tests/PocketPay.UnitTests`.

## SonarQube Cloud

Import the GitHub repository into SonarQube Cloud (EU) and grant its GitHub App access to the repository.
In the project settings, turn off Automatic Analysis to use GitHub Actions and import test coverage.
In GitHub, open **Settings → Secrets and variables → Actions** and add these repository entries.

| Name | Type | Value |
| --- | --- | --- |
| `SONAR_ORGANIZATION` | Variable | Organization key from SonarQube Cloud |
| `SONAR_PROJECT_KEY` | Variable | Project key from SonarQube Cloud |
| `SONAR_TOKEN` | Secret | SonarQube Cloud token with permission to execute analysis |

The **SonarQube Cloud** workflow builds and tests the solution on pushes to `main` and on
same-repository pull requests targeting `main`. It imports the Microsoft coverage XML from
`artifacts/test-results/sonar/` with `sonar.cs.vscoveragexml.reportsPaths`.
Pull requests from forks run the existing PR validation workflow.

After the first analysis of `main`, open a pull request from a branch in this repository.
Open the PR's **Checks** tab to see the SonarQube Cloud Quality Gate and follow its link to the
analysis details. The workflow job reports whether the analysis was uploaded. The SonarQube
Cloud check reports the Quality Gate separately and is informational for merges.

### Fee-cap regression demo

On a disposable local branch, change the fee cap in `src/PocketPay.Domain/Wallet.cs` from `20_000m` to `25_000m`. Run the fee-policy tests with the command below. The case for a transfer of 2,000,001 tomans fails. Restore the cap to `20_000m` and rerun the same command to verify the fix.

```powershell
dotnet test tests/PocketPay.UnitTests --filter "FullyQualifiedName~QuoteAppliesFeePolicy"
```
