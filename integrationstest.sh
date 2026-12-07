#!/usr/bin/env bash
# Integrations- und Systemtests MS1 mit einem Befehl (team#24, team#46):
#   ./integrationstest.sh
# Startet MariaDB und MS1 (docker-compose.integration.yml), fuehrt die Integrationstests gegen die echte DB
# und danach die Postman-Collection mit Newman aus und raeumt auf. Weitere Argumente gehen an "dotnet test".
# Umgebung danach stehen lassen: INTEGRATION_BEHALTEN=1 ./integrationstest.sh
set -uo pipefail
cd "$(dirname "$0")"

projekt=ms1-integration
compose=(docker compose -f docker-compose.integration.yml -p "$projekt")
ergebnisse="${TESTERGEBNISSE:-$PWD/TestResults}"
mkdir -p "$ergebnisse"

aufraeumen() {
  if [ "${INTEGRATION_BEHALTEN:-0}" = "1" ]; then
    echo "Umgebung bleibt stehen. Stoppen: ${compose[*]} down -v"
  else
    "${compose[@]}" down -v --remove-orphans >/dev/null 2>&1
  fi
}
trap aufraeumen EXIT

echo "Starte DB und MS1 ..."
"${compose[@]}" up -d --build --wait || { "${compose[@]}" logs --tail 50; exit 1; }
# MS1 wendet die Migrationen vor dem Start an. Erst wenn /health antwortet, ist die DB bereit.
for _ in $(seq 60); do curl -fs "http://localhost:${MS1_INTEGRATION_PORT:-18081}/health" >/dev/null && break; sleep 1; done

echo "Integrationstests gegen die echte DB ..."
dotnet test tests/Ms1.Api.IntegrationTests "$@"
integration=$?

echo "Postman-Collection mit Newman ..."
pfad() { (cd "$1" && { pwd -W 2>/dev/null || pwd; }); }
MSYS_NO_PATHCONV=1 docker run --rm --network "${projekt}_default" \
  -v "$(pfad tests/postman):/etc/newman" -v "$(pfad "$ergebnisse"):/ergebnisse" \
  postman/newman:6.1.3-alpine run ms1.postman_collection.json -e integration.postman_environment.json \
  -r cli,junit --reporter-junit-export /ergebnisse/newman-ms1.xml
newman=$?

[ "$integration" -eq 0 ] && [ "$newman" -eq 0 ]
