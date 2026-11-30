# CI-Pipeline ms1

Beschreibt die Pipeline-Varianten von ms1 im Rahmen von P3 Teil A ([E4](https://github.com/m324-ap23a-team3/team/issues/9)). Der Vergleich der Varianten und die Begründung der finalen Wahl folgen im Themenblock CI ([team#26](https://github.com/m324-ap23a-team3/team/issues/26)).

**Inhalt**

1. [Variante 1: Ist-Zustand](#1-variante-1-ist-zustand)
2. [Änderungsverlauf](#2-änderungsverlauf)

---

## 1. Variante 1: Ist-Zustand

Stand: `main` bei Commit `41c24d9` (30.11.2026), Datei [`.github/workflows/ci.yml`](../.github/workflows/ci.yml). ms2 verwendet eine inhaltlich identische Kopie.

### 1.1 Aufbau

```mermaid
flowchart LR
    T[Push auf main<br/>oder Pull Request] --> J1
    subgraph J1[Job test]
        direction TB
        C1[checkout] --> S[setup-dotnet 10.0.x] --> R[dotnet restore] --> B[dotnet build -c Release] --> X[dotnet test]
    end
    J1 -->|needs: test| J2
    subgraph J2[Job image]
        direction TB
        C2[checkout] --> L[Login ghcr.io<br/>nur bei Push] --> D[docker build<br/>Push nur bei Push auf main]
    end
```

| Punkt | Ist-Zustand |
|---|---|
| Auslöser | `push` auf `main` und jeder `pull_request`, unabhängig vom Ziel-Branch |
| Runner | `ubuntu-latest`, je Job eine neue VM |
| Job `test` | Restore, Build und Test nacheinander in einem Job. Das ist der Check `test`, den der Branch-Schutz von `main` verlangt. |
| Tests | 51 Tests (xUnit), alle ohne Datenbank: Repository durch `FakeMitarbeiterRepository` ersetzt, Repository-Tests mit EF InMemory |
| Job `image` | Läuft erst nach grünem `test`. Baut das Image mit dem [`Dockerfile`](../Dockerfile) (Multi-Stage: SDK-Image für Restore und Publish, ASP.NET-Image zur Laufzeit) |
| Push des Images | Nur bei Push auf `main`. Bei Pull Requests wird das Image gebaut, aber nicht gepusht. |
| Image-Tags | `ghcr.io/m324-ap23a-team3/ms1:<voller Commit-SHA>` und `:latest` |
| Rechte | Workflow `contents: read`, Job `image` zusätzlich `packages: write`. Login mit `GITHUB_TOKEN`, keine weiteren Secrets |
| Caching | keines (weder NuGet noch Docker-Layer) |

«Ein Job» bezieht sich auf Build und Test: Beides läuft in einem einzigen Job ohne Übergabe von Artefakten. Das Image entsteht in einem zweiten Job, der den Code nochmals auscheckt und im Dockerfile neu kompiliert.

### 1.2 Laufzeit

Gemessen über die Zeitstempel der GitHub-API für die letzten 10 Läufe von `ci.yml` (09.11. bis 30.11.2026, alle erfolgreich, 5 × Push auf `main`, 5 × Pull Request). Angaben in Sekunden, Median mit Spannweite.

| Abschnitt | Push auf `main` | Pull Request | alle 10 Läufe |
|---|---|---|---|
| **Gesamter Lauf** (Start bis Ende) | **66** (65–92) | **65** (52–80) | **66** (52–92) |
| Job `test` | 28 (22–48) | 29 (23–40) | 28 (22–48) |
| davon `dotnet restore` | 10 (8–19) | 11 (7–15) | 10 (7–19) |
| davon `dotnet build` | 8 (5–14) | 6 (6–11) | 7 (5–14) |
| davon `dotnet test` | 4 (4–9) | 5 (5–8) | 5 (4–9) |
| Job `image` | 36 (32–40) | 26 (23–35) | 32 (23–40) |
| davon Docker Build (und Push) | 27 (22–30) | 19 (17–29) | 25 (17–30) |

Beobachtungen:

- Die eigentlichen Tests dauern rund 5 Sekunden (laut Testausgabe 1 Sekunde Ausführung). Der Rest des Jobs `test` ist Vorbereitung: Restore und Build machen zusammen gut die Hälfte aus.
- Mehr als die Hälfte der Gesamtzeit fällt im Job `image` an, auch bei Pull Requests, wo das Image gar nicht gepusht wird.
- Die Jobs laufen nacheinander. Zwischen ihnen liegen jeweils 2–3 Sekunden Wartezeit auf den nächsten Runner.
- Bei Push auf `main` dauert der Docker-Schritt rund 8 Sekunden länger als bei Pull Requests. Das ist der Push nach `ghcr.io`.

Nachmessen:

```bash
gh run list --workflow ci.yml --limit 10
gh run view <run-id> --json jobs --jq '.jobs[] | {name, startedAt, completedAt, steps: [.steps[] | {name, startedAt, completedAt}]}'
```

### 1.3 Schwächen

| # | Schwäche | Folge | Behandelt in |
|---|---|---|---|
| 1 | **Doppelter Build:** Der Job `test` kompiliert den Code, das Dockerfile kompiliert ihn im Job `image` nochmals (eigener Restore und Publish). | Das Image enthält nicht die getesteten Binaries, sondern einen zweiten Build desselben Commits. Kostet rund 7 Sekunden zusätzlich. | [ms1#10](https://github.com/m324-ap23a-team3/ms1/issues/10) (Variante 2 mit Artefakt-Übergabe) |
| 2 | **Kein Caching:** NuGet-Pakete werden bei jedem Lauf neu geladen, das SDK-Image im Docker-Build ebenfalls. | `dotnet restore` ist mit rund 10 Sekunden der längste Schritt im Job `test`. | [team#23](https://github.com/m324-ap23a-team3/team/issues/23) |
| 3 | **Keine Version im Image:** Tags sind nur der Commit-SHA und `latest`. | Ein Deployment kann sich nur auf `latest` (ändert sich bei jedem Merge) oder einen SHA beziehen. Keine Umsetzung von [D2](https://github.com/m324-ap23a-team3/team/issues/18). | [team#27](https://github.com/m324-ap23a-team3/team/issues/27), [team#28](https://github.com/m324-ap23a-team3/team/issues/28) |
| 4 | **Nur Tests ohne Datenbank:** Migrationen, Check-Constraint und Zugriff auf MariaDB werden in der Pipeline nicht geprüft. | Fehler im Zusammenspiel mit der echten DB fallen erst beim Deployment auf. | [team#24](https://github.com/m324-ap23a-team3/team/issues/24) |
| 5 | **Kein Testreport:** Resultate stehen nur im Log des Schritts `dotnet test`. | Bei einem Fehler muss man das Log durchsuchen. Keine Übersicht im Lauf oder im Pull Request. | [team#25](https://github.com/m324-ap23a-team3/team/issues/25) |
| 6 | **Trigger nicht auf die Branching-Strategie abgestimmt:** `pull_request` ohne Filter, kein Trigger für Git-Tags. | Releases nach D2 (Tag `v1.2.0`) lösen heute nichts aus. | [team#25](https://github.com/m324-ap23a-team3/team/issues/25), [team#33](https://github.com/m324-ap23a-team3/team/issues/33) |
| 7 | **Workflow doppelt gepflegt:** ms2 hat eine identische Kopie von `ci.yml`. | Jede Verbesserung muss in beiden Repos nachgezogen werden. | [team#22](https://github.com/m324-ap23a-team3/team/issues/22) (Variante 3) |
| 8 | **Keine `concurrency`-Regel und kein `timeout-minutes`:** Neue Pushes auf denselben Pull Request brechen ältere Läufe nicht ab, ein hängender Schritt läuft bis zum Standard-Timeout von 6 Stunden. | Unnötige Runner-Minuten, bei Fehlern späte Rückmeldung. | noch kein Ticket |

---

## 2. Änderungsverlauf

| Datum | Änderung |
|---|---|
| 30.11.2026 | Variante 1 (Ist-Zustand): Aufbau, Laufzeit aus 10 Läufen, Schwächen ([ms1#9](https://github.com/m324-ap23a-team3/ms1/issues/9)) |
