#!/bin/sh
# Teste de restauracao do backup (rode no servidor, na pasta do docker-compose.prod.yml):
#   ./scripts/restore-test.sh                 # usa o backup mais recente de ./backups
#   ./scripts/restore-test.sh backups/vitta-2026-12-13-0300.sql.gz
# Sobe um Postgres TEMPORARIO (nao mexe no banco de producao), restaura o arquivo, confere as tabelas
# principais e grava o resultado em ./backups/restore-test.json (a Area da Vitta > Saude mostra).
set -eu
cd "$(dirname "$0")/.."
FILE="${1:-$(ls -1t backups/vitta-*.sql.gz 2>/dev/null | head -n 1)}"
OUT=backups/restore-test.json
NAME=vitta-restore-test

result() { # ok mensagem
  printf '{"at":"%s","ok":%s,"message":"%s"}\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$1" "$2" > "$OUT"
  echo "[restore-test] $2"
}

[ -n "$FILE" ] && [ -f "$FILE" ] || { result false "Nenhum backup encontrado em ./backups"; exit 1; }
trap 'docker rm -f "$NAME" >/dev/null 2>&1 || true' EXIT
docker rm -f "$NAME" >/dev/null 2>&1 || true

echo "[restore-test] restaurando $FILE num Postgres temporario..."
docker run -d --name "$NAME" -e POSTGRES_PASSWORD=teste -e POSTGRES_DB=vitta -e POSTGRES_USER=vitta postgres:17-alpine >/dev/null
i=0; until docker exec "$NAME" pg_isready -U vitta >/dev/null 2>&1; do i=$((i+1)); [ $i -gt 60 ] && { result false "Postgres temporario nao subiu"; exit 1; }; sleep 1; done
sleep 2

if ! gunzip -c "$FILE" | docker exec -i "$NAME" psql -q -v ON_ERROR_STOP=1 -U vitta -d vitta >/dev/null 2>restore-test.err; then
  MSG=$(head -c 200 restore-test.err | tr '\n"' '  '); rm -f restore-test.err
  result false "Falhou ao restaurar $(basename "$FILE"): $MSG"; exit 1
fi
rm -f restore-test.err

count() { docker exec "$NAME" psql -tA -U vitta -d vitta -c "SELECT count(*) FROM vitta.$1" 2>/dev/null || echo "?"; }
T=$(count tenants); U=$(count users); C=$(count clients); P=$(count policies)
if [ "$T" = "?" ] || [ "$T" = "0" ]; then result false "Restaurou $(basename "$FILE"), mas sem corretoras (tabela vazia ou ausente)"; exit 1; fi
result true "Restaurou $(basename "$FILE"): $T corretora(s), $U usuario(s), $C cliente(s), $P apolice(s)"
