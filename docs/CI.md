# CI-Pipeline ms1

> **Aktueller Stand:** Seit 30.11.2026 läuft ms1 mit dem gemeinsamen Template aus infra (Variante 3). Aufbau, Teststufen, Vergleich aller Varianten und Begründung der finalen Wahl: [team/docs/CI.md](https://github.com/m324-ap23a-team3/team/blob/main/docs/CI.md). Diese Datei dokumentiert Variante 1 und 2.

Beschreibt die Pipeline-Varianten von ms1 im Rahmen von P3 Teil A ([E4](https://github.com/m324-ap23a-team3/team/issues/9)). Der Vergleich der Varianten und die Begründung der finalen Wahl folgen im Themenblock CI ([team#26](https://github.com/m324-ap23a-team3/team/issues/26)).

**Inhalt**

1. [Variante 1: Ist-Zustand](#1-variante-1-ist-zustand)
2. [Variante 2: getrennte Jobs build → test → publish](#2-variante-2-getrennte-jobs-build--test--publish)
3. [Vergleich Variante 1 und 2](#3-vergleich-variante-1-und-2)
4. [Änderungsverlauf](#4-änderungsverlauf)

---

## 1. Variante 1: Ist-Zustand

Stand: `main` bei Commit `41c24d9` (30.11.2026). Seit [ms1#10](https://github.com/m324-ap23a-team3/ms1/issues/10) läuft in ms1 Variante 2; Variante 1 ist in der Git-History von `.github/workflows/ci.yml` erhalten. ms2 verwendet weiterhin eine inhaltlich identische Kopie von Variante 1.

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
| 1 | **Doppelter Build:** Der Job `test` kompiliert den Code, das Dockerfile kompiliert ihn im Job `image` nochmals (eigener Restore und Publish). | Das Image enthält nicht die getesteten Binaries, sondern einen zweiten Build desselben Commits. Kostet rund 7 Sekunden zusätzlich. | [ms1#10](https://github.com/m324-ap23a-team3/ms1/issues/10) (Variante 2 mit Artefakt-Übergabe), behoben |
| 2 | **Kein Caching:** NuGet-Pakete werden bei jedem Lauf neu geladen, das SDK-Image im Docker-Build ebenfalls. | `dotnet restore` ist mit rund 10 Sekunden der längste Schritt im Job `test`. | [team#23](https://github.com/m324-ap23a-team3/team/issues/23) |
| 3 | **Keine Version im Image:** Tags sind nur der Commit-SHA und `latest`. | Ein Deployment kann sich nur auf `latest` (ändert sich bei jedem Merge) oder einen SHA beziehen. Keine Umsetzung von [D2](https://github.com/m324-ap23a-team3/team/issues/18). | [team#27](https://github.com/m324-ap23a-team3/team/issues/27), [team#28](https://github.com/m324-ap23a-team3/team/issues/28) |
| 4 | **Nur Tests ohne Datenbank:** Migrationen, Check-Constraint und Zugriff auf MariaDB werden in der Pipeline nicht geprüft. | Fehler im Zusammenspiel mit der echten DB fallen erst beim Deployment auf. | [team#24](https://github.com/m324-ap23a-team3/team/issues/24) |
| 5 | **Kein Testreport:** Resultate stehen nur im Log des Schritts `dotnet test`. | Bei einem Fehler muss man das Log durchsuchen. Keine Übersicht im Lauf oder im Pull Request. | [team#25](https://github.com/m324-ap23a-team3/team/issues/25) |
| 6 | **Trigger nicht auf die Branching-Strategie abgestimmt:** `pull_request` ohne Filter, kein Trigger für Git-Tags. | Releases nach D2 (Tag `v1.2.0`) lösen heute nichts aus. | [team#25](https://github.com/m324-ap23a-team3/team/issues/25), [team#33](https://github.com/m324-ap23a-team3/team/issues/33) |
| 7 | **Workflow doppelt gepflegt:** ms2 hat eine identische Kopie von `ci.yml`. | Jede Verbesserung muss in beiden Repos nachgezogen werden. | [team#22](https://github.com/m324-ap23a-team3/team/issues/22) (Variante 3) |
| 8 | **Keine `concurrency`-Regel und kein `timeout-minutes`:** Neue Pushes auf denselben Pull Request brechen ältere Läufe nicht ab, ein hängender Schritt läuft bis zum Standard-Timeout von 6 Stunden. | Unnötige Runner-Minuten, bei Fehlern späte Rückmeldung. | noch kein Ticket |

---

## 2. Variante 2: getrennte Jobs build → test → publish

Datei [`.github/workflows/ci.yml`](../.github/workflows/ci.yml) und [`Dockerfile.ci`](../Dockerfile.ci). Auslöser, Runner, Rechte und Image-Tags sind unverändert gegenüber Variante 1, damit sich die Laufzeiten vergleichen lassen.

### 2.1 Aufbau

```mermaid
flowchart LR
    T[Push auf main<br/>oder Pull Request] --> B
    subgraph B[Job build]
        direction TB
        B1[restore] --> B2[build -c Release] --> B3[publish --no-build]
    end
    B -->|Artefakt build<br/>bin/ und obj/| X
    subgraph X[Job test]
        direction TB
        X1[restore<br/>nur Pakete] --> X2[test --no-build] --> X3[Prüfung:<br/>Testresultat vorhanden]
    end
    B -->|Artefakt publish| P
    X -->|needs: test| P
    subgraph P[Job publish]
        direction TB
        P1[Login ghcr.io<br/>nur bei Push] --> P2[docker build mit Dockerfile.ci<br/>Push nur bei Push auf main]
    end
```

| Job | Aufgabe | Übergabe |
|---|---|---|
| `build` | Restore, Build (`-c Release`) und `dotnet publish --no-build`. Einziger Ort, an dem kompiliert wird. | lädt zwei Artefakte hoch: `build` (`bin/` und `obj/` beider Projekte, ca. 22 MB) und `publish` (Publish-Ausgabe, ca. 2.6 MB). Aufbewahrung 1 Tag. |
| `test` | Lädt `build` herunter und führt `dotnet test --no-build` aus. Heisst weiterhin `test`, weil der Branch-Schutz von `main` diesen Check verlangt. | – |
| `publish` | Läuft nur, wenn `build` und `test` grün sind. Lädt `publish` herunter und baut das Image mit `Dockerfile.ci`. | Image nach `ghcr.io` (nur bei Push auf `main`) |

`Dockerfile.ci` enthält nur noch die Laufzeit-Stufe (ASP.NET-Image) und kopiert die Publish-Ausgabe hinein. Das bisherige `Dockerfile` bleibt für lokale Builds ohne vorheriges `dotnet publish`.

### 2.2 Stolperstein: grüner Test-Job ohne Tests

Der erste Lauf war grün, `dotnet test` hat aber **keinen einzigen Test ausgeführt** und nichts ausgegeben ([Lauf 46386106539](https://github.com/m324-ap23a-team3/ms1/actions/runs/46386106539)).

Ursache: Die Dateien in `obj/` (`*.nuget.g.props`, `*.nuget.g.targets`) verweisen auf NuGet-Pakete im Paket-Cache des Runners (`~/.nuget/packages`). Der Runner des Jobs `test` ist eine neue VM ohne diese Pakete. MSBuild überspringt die fehlenden Imports stillschweigend, dadurch fehlen die Targets von `Microsoft.NET.Test.Sdk`, und `dotnet test` behandelt das Projekt nicht als Testprojekt.

Lösung im Job `test`:

- `dotnet restore` vor dem Test. Das lädt nur die Pakete in den Cache, kompiliert nichts. Getestet werden weiterhin die Binaries aus dem Job `build`.
- `dotnet test` schreibt ein TRX-Resultat. Ein eigener Schritt «Testresultate vorhanden» lässt den Job fehlschlagen, wenn keine TRX-Datei entstanden ist. So fällt ein solcher Fehler künftig auf.

### 2.3 Laufzeit

Gemessen über die Zeitstempel der GitHub-API, 5 Läufe desselben Commits im Pull Request [ms1#20](https://github.com/m324-ap23a-team3/ms1/pull/20) ([Lauf 46386421323](https://github.com/m324-ap23a-team3/ms1/actions/runs/46386421323), Versuche 1–5, 30.11.2026, alle erfolgreich, je 51 Tests bestanden). Angaben in Sekunden, Median mit Spannweite.

| Abschnitt | Pull Request |
|---|---|
| **Gesamter Lauf** (Start bis Ende) | **82** (75–94) |
| Start bis Testresultat | 62 (59–66) |
| Job `build` | 34 (29–36) |
| davon `dotnet restore` | 12 (6–15) |
| davon `dotnet build` | 9 (7–11) |
| davon `dotnet publish --no-build` | 1 (1–2) |
| davon Upload der Artefakte | je ca. 2 |
| Job `test` | 24 (20–27) |
| davon Download Artefakt | 2 (1–3) |
| davon `dotnet restore` | 10 (6–13) |
| davon `dotnet test` | 5 (4–7) |
| Job `publish` | 15 (12–24) |
| davon Download Artefakt | 2 (1–3) |
| davon Docker Build | 5 (4–9) |

Läufe bei Push auf `main` (mit Push des Images) gibt es erst nach dem Merge. Nachmessen wie in [1.2](#12-laufzeit).

---

## 3. Vergleich Variante 1 und 2

Basis: Pull-Request-Läufe, Median in Sekunden (Variante 1: 5 Läufe aus [1.2](#12-laufzeit), Variante 2: 5 Läufe aus [2.3](#23-laufzeit)).

| Kriterium | Variante 1 | Variante 2 | Unterschied |
|---|---|---|---|
| Gesamter Lauf | 65 | 82 | **+17 s** |
| Start bis Testresultat | 36 | 62 | **+26 s** |
| Docker-Build im Image-Job | 19 | 5 | −14 s |
| Jobs nacheinander | 2 | 3 | +1 (Runner-Start, Checkout, Setup) |
| `dotnet restore` | 1× im Job, 1× im Dockerfile | 2× (build, test), keiner im Dockerfile | gleich viele, an anderer Stelle |
| Kompiliert | 2× (Job `test`, Dockerfile) | 1× (Job `build`) | −1 |
| Image enthält die getesteten Binaries | nein | **ja** | |
| Fehlgeschlagene Stufe ablesbar | Build und Test im selben Job | eigener Job je Stufe | |
| Artefakte für spätere Jobs | keine | `build` und `publish` | |
| Komplexität | 1 Datei, 2 Jobs | 2 Dateien (`ci.yml`, `Dockerfile.ci`), 3 Jobs, Artefakt-Übergabe | höher |

Einschätzung:

- **Variante 2 ist langsamer.** Die Rückmeldung im Pull Request kommt rund 26 Sekunden später, weil Build und Test nicht mehr im selben Job laufen. Der zusätzliche Job kostet Runner-Start, Checkout, Setup, Artefakt-Transfer und einen zweiten Restore.
- **Variante 2 ist korrekter.** Das ausgelieferte Image enthält genau die Binaries, die getestet wurden. In Variante 1 ist das nur angenommen, weil das Dockerfile denselben Commit nochmals kompiliert (Schwäche 1 in [1.3](#13-schwächen)).
- **Variante 2 ist die bessere Grundlage für die weiteren Tickets.** Integrationstests mit DB ([team#24](https://github.com/m324-ap23a-team3/team/issues/24)) und der Systemtest können als eigene Jobs dasselbe Artefakt nutzen, und der Publish-Job für die Versionierung ([team#28](https://github.com/m324-ap23a-team3/team/issues/28)) ist bereits abgetrennt.
- Ein grosser Teil der Mehrzeit ist der zweite Restore. NuGet-Caching ([team#23](https://github.com/m324-ap23a-team3/team/issues/23)) sollte ihn in beiden Jobs deutlich verkürzen.
- Die Messung ist klein: 5 Läufe je Variante, Variante 1 über drei Wochen verteilt, Variante 2 am selben Tag. Unterschiede von wenigen Sekunden sind nicht belastbar, die Grössenordnung schon.

Die finale Wahl zwischen den Varianten (inkl. Variante 3, [team#22](https://github.com/m324-ap23a-team3/team/issues/22)) wird im Themenblock CI ([team#26](https://github.com/m324-ap23a-team3/team/issues/26)) begründet.

---

## 4. Änderungsverlauf

| Datum | Änderung |
|---|---|
| 30.11.2026 | Variante 1 (Ist-Zustand): Aufbau, Laufzeit aus 10 Läufen, Schwächen ([ms1#9](https://github.com/m324-ap23a-team3/ms1/issues/9)) |
| 30.11.2026 | Variante 2: getrennte Jobs build → test → publish, Laufzeit aus 5 Läufen, Vergleich mit Variante 1 ([ms1#10](https://github.com/m324-ap23a-team3/ms1/issues/10)) |
