# VerifiWorker

A .NET 10 Worker Service that runs on the Jonel **Archer** batch computer. It reads concrete batch records from one or more Archer SQL Server databases and sends them as tickets to the **Verifi Hub API** (`https://hub.verificoncrete.com/api/`). It can run as a console app or as a Windows Service.

## How it works

1. A [Coravel](https://docs.coravel.net/) scheduler runs `Processor` every **15 seconds**. A new run doesn't start while the previous one is still running.
2. For each configured plant, `ArcherConnector` queries the Archer database for batch results from the last **2 hours**.
3. Results are grouped by ticket ID. Each ticket that hasn't been processed yet is converted to Verifi ticket XML (`verifi-ticket`, schema 1.3).
4. `VerifiConnector` posts the XML to `ticket/v1.0` with the plant's Verifi credentials in the `verifi-user` and `verifi-user-pass` headers.
5. `TicketTracker` records each successfully uploaded ticket in a local SQLite database (`ticket-tracker.db` in the application directory). This makes sure each ticket is sent only once per plant.

## Project structure

| Path | Description |
|------|-------------|
| `Program.cs` | Host setup: configuration, Serilog, HttpClient, DI, scheduler, Windows Service support |
| `Processor.cs` | Scheduled job that processes each plant and builds the ticket XML |
| `ProcessorOptions.cs` | Per-plant processor settings |
| `TicketTracker.cs` | SQLite store for tickets that have been processed |
| `Archer/` | Archer SQL Server connector and its options |
| `Verifi/` | Verifi Hub API connector |
| `Models/` | Plant configuration plus Archer, Processor and Verifi data models |

## Prerequisites

- [.NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) (SDK to build, runtime to run)
- **Archer remote SQL access:** Jonel must set up remote SQL access to Archer. They provide a SQL username and password with read-only access to the Archer database.
- **Verifi API credentials:** Verifi provides an API username and password for each plant.

## Configuration

Edit `appsettings.json` with the settings for your site. You can also override settings with `appsettings.{Environment}.json`, environment variables, or command-line arguments.

### Plants

```json
"Plants": [
  {
    "Name": "PlantA",
    "Archer": {
      "ConnectionString": "Server=...;Database=archer;User Id=archerreadonly;Password=...;TrustServerCertificate=True"
    },
    "Verifi": {
      "Login": "PlantA",
      "Password": "...",
      "IsTestingMode": true
    },
    "Processor": {
      "MultiLane": false,
      "IsMetric": true,
      "IsRegionalPrefix": true
    }
  }
]
```

| Setting | Description |
|---------|-------------|
| `Name` | Plant name. Used in logs and as the key for ticket tracking. |
| `Archer.ConnectionString` | SQL Server connection string for the plant's Archer database. |
| `Verifi.Login` / `Verifi.Password` | Verifi Hub API credentials. |
| `Verifi.IsTestingMode` | When `true`, the worker builds and logs the XML but does **not** post it, and doesn't record the ticket as processed. |
| `Processor.MultiLane` | When `true`, includes the lane (destination) as the plant `sequence` attribute. |
| `Processor.IsMetric` | Selects metric or imperial units for Archer values. |
| `Processor.IsRegionalPrefix` | Set to `true` for regional plants. Adds an `R` to the front of the mix code sent to Verifi. See [Regional prefix](#regional-prefix). |

### Regional prefix

The mix code is read from field `5` of the Archer dispatch ticket and sent to Verifi in the `<mix><mix-code>` element.

Verifi uses the regional prefix in its machine learning: it needs to know which loads come from regional plants. The same mixes are used at both metro and regional plants, so the mixes themselves are **not** renamed in Archer or anywhere else. The worker only adds an `R` to the front of the mix code in tickets it sends to Verifi from regional plants.

Set `IsRegionalPrefix` to `true` for regional plants and `false` for metro plants:

| Plant type | `IsRegionalPrefix` | Archer mix code | Mix code sent to Verifi |
|------------|--------------------|-----------------|-------------------------|
| Metro | `false` | `32MPA20` | `32MPA20` |
| Regional | `true` | `32MPA20` | `R32MPA20` |

This is set per plant, so one worker can serve both metro and regional plants. The prefix only changes the data sent to Verifi; Archer's mix data stays the same.

### Logging

Logging uses [Serilog](https://serilog.net/) and is configured in the `Serilog` section. The default configuration writes to:

- Console
- A daily rolling file at `c:\verifilogs\Verifi_Worker_.txt`
- An HTTP endpoint (`Serilog.Sinks.Http`)

> **Note:** The HTTP sink requires the `Serilog.Sinks.Http` package. Add that package to the project, or remove the sink from the configuration.

> **Security:** Don't commit real connection strings or passwords.

## Running

```pwsh
dotnet run --project VerifiWorker
```

Keep `IsTestingMode` set to `true` until you've checked the generated XML in the logs.

## Installing as a Windows Service

Publish the app, then open an **administrator** command prompt and run:

```pwsh
dotnet publish VerifiWorker -c Release -r win-x64 -o C:\Services\VerifiWorker
sc.exe create VerifiWorker binPath= "C:\Services\VerifiWorker\VerifiWorker.exe" start= auto
sc.exe start VerifiWorker
```

The service account needs write access to the install directory (for `ticket-tracker.db`) and to the log directory.

## Dependencies

- Coravel (scheduling)
- Microsoft.Data.SqlClient (Archer database access)
- Microsoft.Data.Sqlite (ticket tracking)
- Microsoft.Extensions.Hosting, Hosting.WindowsServices, Http
- Serilog (Console, File and Configuration integrations)
