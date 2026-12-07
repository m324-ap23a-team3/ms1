# ms1 – Verwaltung von Mitarbeitern

Teil von **M324 Projekt 4: Ticketsystem**. Team-Repo: [m324-ap23a-team3/team](https://github.com/m324-ap23a-team3/team)

- Stack: C# / ASP.NET Core Web API (.NET 10), EF Core mit MariaDB (Pomelo), Tests mit xUnit
- Pipeline: `.github/workflows/ci.yml` ruft das Template [`service.yml`](https://github.com/m324-ap23a-team3/infra/blob/main/.github/workflows/service.yml) aus infra auf. Bei jedem Pull Request und auf `main`: Lint, Build, Unit Tests mit Coverage, Integrations- und Systemtests mit Newman, Testreport in der Zusammenfassung des Laufs. Bei Merge auf `main` zusätzlich Release `vX.Y.Z` und Image `ghcr.io/m324-ap23a-team3/ms1:X.Y.Z`. Aufbau und Varianten: [team/docs/CI.md](https://github.com/m324-ap23a-team3/team/blob/main/docs/CI.md)
- Rechte: Team `devops` (alle Mitglieder, Maintain). `main` ist geschützt: Pull Request mit 1 Approval und grünem Check `ci / test`

## Lokal

Voraussetzungen: .NET 10 SDK, Docker.

```bash
docker compose up -d                  # lokale MariaDB auf Port 3306
dotnet run --project src/Ms1.Api      # wendet Migrationen beim Start an (Development)
dotnet test                           # Unit Tests, braucht keine Datenbank
dotnet format --verify-no-changes     # Lint wie in der Pipeline, korrigieren mit: dotnet format
./integrationstest.sh                 # Integrations- und Postman-Tests mit Docker (siehe Tests)
```

Health-Check: `GET /health` prüft auch die Datenbank (`200` mit `"datenbank": "ok"`, sonst `503` mit `"datenbank": "nicht erreichbar"`, Prüfung auf 3 Sekunden begrenzt). `GET /health/live` prüft nur, ob der Prozess läuft.

## API

OpenAPI-Beschreibung mit Beispielen (auch für die Fehlerfälle): **[docs/openapi.json](docs/openapi.json)**. Die laufende App liefert sie unter `GET /openapi/v1.json`.

| Methode | Route | User Story | Antworten |
|---|---|---|---|
| `POST` | `/api/mitarbeiter` | US1 Mitarbeiter erfassen | `201` Mitarbeiter mit ID · `400` Meldung pro Feld · `503` DB nicht erreichbar |
| `GET` | `/api/mitarbeiter` | US2 Alle Mitarbeiter auslesen (wird von MS2 verwendet) | `200` Liste (auch leer, mit Meldung) · `503` DB nicht erreichbar |
| `GET` | `/health` | – | `200`, `503` wenn die Datenbank nicht erreichbar ist |
| `GET` | `/health/live` | – | `200` |

```bash
curl -X POST localhost:5181/api/mitarbeiter -H 'Content-Type: application/json' \
  -d '{"vorname":"Max","nachname":"Muster","beitrittsdatum":"15.05.2021","skilllevel":4}'
curl localhost:5181/api/mitarbeiter
```

Fehler kommen als ProblemDetails (RFC 9457). `docs/openapi.json` nach Änderungen an den Endpunkten neu erzeugen: App starten, dann `curl localhost:5181/openapi/v1.json > docs/openapi.json`.

## Datenbank

| | |
|---|---|
| DB | MariaDB 11.4, eigene Instanz nur für MS1 (`docker-compose.yml`) |
| Tabelle | `Mitarbeiter`: `Id` (auto), `Vorname`, `Nachname`, `Beitrittsdatum` (date), `Skilllevel` (1–5, Check-Constraint) |
| Connection-String | nur über Konfiguration: `ConnectionStrings:Ms1Db` (lokal in `appsettings.Development.json`, sonst Umgebungsvariable `ConnectionStrings__Ms1Db`) |
| Migrationen | `src/Ms1.Api/Data/Migrations`. Beim Start angewendet, wenn `Datenbank:MigrationBeimStart=true` |

Neue Migration erstellen:

```bash
dotnet tool restore
dotnet ef migrations add <Name> --project src/Ms1.Api --output-dir Data/Migrations
```

Das Passwort in `docker-compose.yml` und `appsettings.Development.json` gilt nur für die lokale Entwicklungs-DB. Eigene Werte lassen sich über eine `.env`-Datei (`MS1_DB_PASSWORT`, `MS1_DB_PORT`) setzen; die Datei ist in `.gitignore`.

## Architektur

Endpoints → Service → `IMitarbeiterRepository` → EF Core/MariaDB. Die Tests ersetzen das Repository durch `FakeMitarbeiterRepository` und laufen ohne Datenbank. Beschreibung: [team/docs/Applikation.md](https://github.com/m324-ap23a-team3/team/blob/main/docs/Applikation.md#ms1-testbare-architektur)

## Tests

| Stufe | Befehl | Inhalt |
|---|---|---|
| Lint | `dotnet format --verify-no-changes` | Code-Style aus `.editorconfig` |
| Unit | `dotnet test` | Projekt `tests/Ms1.Api.Tests` (Tabelle unten), ohne Datenbank |
| Integration | `./integrationstest.sh` | Projekt `tests/Ms1.Api.IntegrationTests`: US1 und US2 gegen eine echte MariaDB (`docker-compose.integration.yml`), nicht in `Ms1.slnx` |
| API von aussen | `./integrationstest.sh` | `tests/postman/ms1.postman_collection.json` mit Newman gegen MS1 im Container: Health, US1 Happy und Sad Path, US2 |

Die Pipeline führt alle Stufen bei jedem Pull Request aus. `./integrationstest.sh` braucht Docker und Bash (unter Windows Git Bash), räumt danach auf und schreibt die Resultate nach `TestResults/`. Die Collection lässt sich auch in Postman öffnen, Basis-URL `ms1Url` in `tests/postman/integration.postman_environment.json`, lokal z. B. `http://localhost:18081` mit `INTEGRATION_BEHALTEN=1 ./integrationstest.sh`.

Unit Tests: alle laufen ohne Datenbank (Repository durch `FakeMitarbeiterRepository` ersetzt). Jeder Test ist im Code mit `/// <summary>` beschrieben (Was wird geprüft, Happy oder Sad Path, welches Abnahmekriterium).

| Datei | Ebene | Inhalt |
|---|---|---|
| `tests/Ms1.Api.Tests/US1/MitarbeiterErfassenServiceTests.cs` | Unit (Service) | US1: gültiger Mitarbeiter, Grenzwerte, Datumsformate, Skilllevel 0/6, fehlende Felder, DB-Fehler |
| `tests/Ms1.Api.Tests/US1/MitarbeiterErfassenApiTests.cs` | API (HTTP) | US1: 201 mit Mitarbeiter, 400 mit Meldung pro Feld, falscher Typ, ungültiges JSON, 503 bei DB-Fehler |
| `tests/Ms1.Api.Tests/US2/MitarbeiterAuslesenServiceTests.cs` | Unit (Service) | US2: Liste mit Einträgen, leere Liste mit Meldung, Fehler beim Laden, 10'000 Einträge |
| `tests/Ms1.Api.Tests/US2/MitarbeiterAuslesenApiTests.cs` | API (HTTP) | US2: erfasster Mitarbeiter erscheint in der Übersicht, leere Liste, JSON-Format für MS2, 503, 405 |
| `tests/Ms1.Api.Tests/US2/MitarbeiterRepositoryTests.cs` | Repository (EF InMemory) | US2 AK4: kein Change-Tracking, Sortierung nach ID |
| `tests/Ms1.Api.Tests/OpenApiTests.cs` | API (HTTP) | OpenAPI-Beschreibung enthält beide Endpunkte mit Beispielen für jeden Statuscode |
