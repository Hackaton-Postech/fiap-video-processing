#!/usr/bin/env bash
# Teste do cache Redis da listagem: gravacao com validade, invalidacao pelo status e API de pe com o Redis parado.
# Uso (com o compose no ar): bash scripts/smoke-cache.sh
set -u
cd "$(dirname "$0")/.."
set -a; . ./.env; set +a

AUTH=${AUTH_URL:-http://localhost:5001}
API=${VIDEOS_URL:-http://localhost:5002}
SENHA='Senha12345'
EMAIL="cache-$RANDOM$RANDOM@teste.com"
AMOSTRA=scripts/amostra.mp4
FALHAS=0

ok()    { echo "  OK     - $1"; }
falha() { echo "  FALHA  - $1"; FALHAS=$((FALHAS + 1)); }
fim()   { docker compose start redis > /dev/null 2>&1; echo "RESULTADO: $FALHAS falha(s)"; [ "$FALHAS" -eq 0 ]; exit $?; }
chaves() { docker compose exec -T redis redis-cli --scan --pattern '*videos:lista:*' | tr -d '\r' | sort; }

echo '1) Autenticacao e upload'
curl -s -o /dev/null -X POST "$AUTH/auth/register" -H 'Content-Type: application/json' \
  -d "{\"nome\":\"Cache\",\"email\":\"$EMAIL\",\"senha\":\"$SENHA\"}"
TOKEN=$(curl -s -X POST "$AUTH/auth/login" -H 'Content-Type: application/json' \
  -d "{\"email\":\"$EMAIL\",\"senha\":\"$SENHA\"}" | sed -n 's/.*"token":"\([^"]*\)".*/\1/p')
if [ -n "$TOKEN" ]; then ok 'login retornou token'; else falha 'login sem token'; fim; fi
ID=$(curl -s -X POST "$API/videos" -H "Authorization: Bearer $TOKEN" -F "arquivo=@$AMOSTRA;type=video/mp4" | sed -n 's/.*"id":"\([^"]*\)".*/\1/p')
if [ -n "$ID" ]; then ok "upload aceito: $ID"; else falha 'upload recusado'; fim; fi

echo '2) Listagem grava no Redis, com validade'
ANTES=$(chaves)
curl -s -o /dev/null -H "Authorization: Bearer $TOKEN" "$API/videos"
DEPOIS=$(chaves)
NOVA=$(comm -13 <(echo "$ANTES") <(echo "$DEPOIS") | head -n 1)
if [ -n "$NOVA" ]; then ok "chave gravada no Redis: $NOVA"; else falha 'nenhuma chave nova no Redis'; fi
TTL=$(docker compose exec -T redis redis-cli ttl "$NOVA" | tr -d '\r')
if [ "${TTL:--2}" -ge 1 ] 2>/dev/null && [ "$TTL" -le 30 ]; then ok "validade de ${TTL}s"; else falha "validade inesperada: ${TTL:-vazia}"; fi

echo '3) Mudanca de status invalida o cache'
CONCLUIDO=0
for _ in $(seq 1 45); do
  if curl -s -H "Authorization: Bearer $TOKEN" "$API/videos/$ID" | grep -q '"status":"Concluido"'; then CONCLUIDO=1; break; fi
  sleep 2
done
if [ "$CONCLUIDO" -eq 1 ]; then ok 'video concluido'; else falha 'video nao concluiu em 90s'; fi
LISTA=$(curl -s -H "Authorization: Bearer $TOKEN" "$API/videos")
if echo "$LISTA" | grep -o "\"id\":\"$ID\"[^}]*" | grep -q '"status":"Concluido"'; then
  ok 'listagem ja mostra Concluido (cache invalidado, sem esperar a validade)'
else
  falha 'listagem desatualizada apos a mudanca de status'
fi

echo '4) Redis parado: a API continua respondendo'
docker compose stop redis > /dev/null 2>&1
RESP=$(curl -s -o /dev/null -w '%{http_code} %{time_total}' -H "Authorization: Bearer $TOKEN" "$API/videos")
if [ "${RESP%% *}" = "200" ]; then ok "GET /videos respondeu 200 em ${RESP##* }s com o Redis parado"; else falha "GET /videos respondeu $RESP com o Redis parado"; fi

fim
