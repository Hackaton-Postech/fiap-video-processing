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

upload() {
  curl -s -X POST "$API/videos" -H "Authorization: Bearer $TOKEN" -F "arquivo=@$AMOSTRA;type=video/mp4" \
    | sed -n 's/.*"id":"\([^"]*\)".*/\1/p'
}
espera_concluido() {
  for _ in $(seq 1 45); do
    curl -s -H "Authorization: Bearer $TOKEN" "$API/videos/$1" | grep -q '"status":"Concluido"' && return 0
    sleep 2
  done
  return 1
}

echo '1) Autenticacao e upload'
curl -s -o /dev/null -X POST "$AUTH/auth/register" -H 'Content-Type: application/json' \
  -d "{\"nome\":\"Cache\",\"email\":\"$EMAIL\",\"senha\":\"$SENHA\"}"
TOKEN=$(curl -s -X POST "$AUTH/auth/login" -H 'Content-Type: application/json' \
  -d "{\"email\":\"$EMAIL\",\"senha\":\"$SENHA\"}" | sed -n 's/.*"token":"\([^"]*\)".*/\1/p')
if [ -n "$TOKEN" ]; then ok 'login retornou token'; else falha 'login sem token'; fim; fi
ID=$(upload)
if [ -n "$ID" ]; then ok "upload aceito: $ID"; else falha 'upload recusado'; fim; fi

echo '2) Listagem grava no Redis, com validade'
# Espera o video terminar antes: os eventos de status apagam a entrada do cache e confundiriam a medicao da validade.
if espera_concluido "$ID"; then ok 'primeiro video concluido'; else falha 'primeiro video nao concluiu em 90s'; fi
ANTES=$(chaves)
curl -s -o /dev/null -H "Authorization: Bearer $TOKEN" "$API/videos"
DEPOIS=$(chaves)
NOVA=$(comm -13 <(echo "$ANTES") <(echo "$DEPOIS") | head -n 1)
if [ -n "$NOVA" ]; then ok "chave gravada no Redis: $NOVA"; else falha 'nenhuma chave nova no Redis'; fi
TTL=$(docker compose exec -T redis redis-cli ttl "$NOVA" | tr -d '\r')
if [ "${TTL:--2}" -ge 1 ] 2>/dev/null && [ "$TTL" -le 30 ]; then ok "validade de ${TTL}s"; else falha "validade inesperada: ${TTL:-vazia}"; fi

echo '3) Mudanca de status invalida o cache'
ID2=$(upload)
if [ -n "$ID2" ]; then ok "segundo upload aceito: $ID2"; else falha 'segundo upload recusado'; fim; fi
LISTA0=$(curl -s -H "Authorization: Bearer $TOKEN" "$API/videos")
if echo "$LISTA0" | grep -o "\"id\":\"$ID2\"[^}]*" | grep -q '"status":"Concluido"'; then
  echo '  (inconclusivo: o video ja tinha concluido antes da primeira listagem)'
else
  ok 'primeira listagem guardada com o video ainda em processamento'
fi
if espera_concluido "$ID2"; then ok 'segundo video concluido'; else falha 'segundo video nao concluiu em 90s'; fi
LISTA=$(curl -s -H "Authorization: Bearer $TOKEN" "$API/videos")
if echo "$LISTA" | grep -o "\"id\":\"$ID2\"[^}]*" | grep -q '"status":"Concluido"'; then
  ok 'listagem ja mostra Concluido (cache invalidado, sem esperar a validade)'
else
  falha 'listagem desatualizada apos a mudanca de status'
fi

echo '4) Redis parado: o disjuntor faz so a primeira requisicao esperar'
docker compose stop redis > /dev/null 2>&1
R1=$(curl -s -o /dev/null -w '%{http_code} %{time_total}' -H "Authorization: Bearer $TOKEN" "$API/videos")
R2=$(curl -s -o /dev/null -w '%{http_code} %{time_total}' -H "Authorization: Bearer $TOKEN" "$API/videos")
if [ "${R1%% *}" = "200" ] && [ "${R2%% *}" = "200" ]; then ok "as duas chamadas responderam 200 (primeira em ${R1##* }s, segunda em ${R2##* }s)"; else falha "respostas com o Redis parado: $R1 | $R2"; fi
if LC_ALL=C awk -v t="${R2##* }" 'BEGIN { exit (t + 0 < 1.0) ? 0 : 1 }'; then ok "segunda chamada rapida (${R2##* }s): circuito aberto"; else falha "segunda chamada lenta (${R2##* }s): o disjuntor nao agiu"; fi

echo '5) Redis volta: o cache volta a gravar depois da janela do disjuntor'
docker compose start redis > /dev/null 2>&1
for _ in $(seq 1 30); do docker compose exec -T redis redis-cli ping 2> /dev/null | grep -q PONG && break; sleep 1; done
docker compose exec -T redis redis-cli flushall > /dev/null 2>&1
RECUPEROU=0
for _ in $(seq 1 14); do
  curl -s -o /dev/null -H "Authorization: Bearer $TOKEN" "$API/videos"
  if [ -n "$(chaves)" ]; then RECUPEROU=1; break; fi
  sleep 5
done
if [ "$RECUPEROU" -eq 1 ]; then ok 'cache voltou a gravar no Redis'; else falha 'cache nao voltou a gravar em 70s'; fi

fim
