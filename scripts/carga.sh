#!/usr/bin/env bash
# Teste de carga: envia N videos de uma vez e acompanha ate todos terminarem.
# Uso (com o compose no ar):  bash scripts/carga.sh [N] [--matar-worker]
# Variaveis opcionais: AMOSTRA=<arquivo de video>  LIMITE_SEGUNDOS=<tempo maximo de espera>
set -u
cd "$(dirname "$0")/.."
set -a; . ./.env; set +a

N=${1:-30}
MATAR=0
[ "${2:-}" = "--matar-worker" ] && MATAR=1
AUTH=${AUTH_URL:-http://localhost:5001}
API=${VIDEOS_URL:-http://localhost:5002}
AMOSTRA=${AMOSTRA:-scripts/amostra.mp4}
LIMITE=${LIMITE_SEGUNDOS:-300}
SENHA='Senha12345'
EMAIL="carga-$RANDOM$RANDOM@teste.com"

[ -f "$AMOSTRA" ] || { echo "Falta $AMOSTRA"; exit 1; }
WORKERS=$(docker compose ps -q worker 2>/dev/null | wc -l | tr -d ' ')
echo "Workers no ar: $WORKERS | Videos: $N | Amostra: $AMOSTRA"

curl -s -o /dev/null -X POST "$AUTH/auth/register" -H 'Content-Type: application/json' \
  -d "{\"nome\":\"Carga\",\"email\":\"$EMAIL\",\"senha\":\"$SENHA\"}"
TOKEN=$(curl -s -X POST "$AUTH/auth/login" -H 'Content-Type: application/json' \
  -d "{\"email\":\"$EMAIL\",\"senha\":\"$SENHA\"}" | sed -n 's/.*"token":"\([^"]*\)".*/\1/p')
[ -n "$TOKEN" ] || { echo 'Falha no login'; exit 1; }

INICIO=$(date +%s)
LOGSINCE=$(date -u +%Y-%m-%dT%H:%M:%SZ)
TMP=$(mktemp -d)
for i in $(seq 1 "$N"); do
  curl -s -o /dev/null -w '%{http_code}\n' -X POST "$API/videos" -H "Authorization: Bearer $TOKEN" \
    -F "arquivo=@$AMOSTRA;type=video/mp4" > "$TMP/$i.txt" &
done
if [ "$MATAR" -eq 1 ]; then
  (
    sleep 3
    ALVO=$(docker compose ps -q worker | head -n 1)
    [ -n "$ALVO" ] && docker kill "$ALVO" > /dev/null && echo '>>> um worker foi derrubado de proposito'
  ) &
fi
wait
ACEITOS=$(cat "$TMP"/*.txt | grep -c '^202$')
echo "Upload: $ACEITOS de $N aceitos (202) em $(( $(date +%s) - INICIO ))s"
rm -rf "$TMP"

CONCLUIDOS=0
ERROS=0
while :; do
  LISTA=$(curl -s -H "Authorization: Bearer $TOKEN" "$API/videos")
  CONCLUIDOS=$(echo "$LISTA" | grep -o '"status":"Concluido"' | wc -l | tr -d ' ')
  ERROS=$(echo "$LISTA" | grep -o '"status":"Erro"' | wc -l | tr -d ' ')
  PROC=$(echo "$LISTA" | grep -o '"status":"Processando"' | wc -l | tr -d ' ')
  PEND=$(echo "$LISTA" | grep -o '"status":"Pendente"' | wc -l | tr -d ' ')
  DECORRIDO=$(( $(date +%s) - INICIO ))
  echo "  [${DECORRIDO}s] pendente=$PEND processando=$PROC concluido=$CONCLUIDOS erro=$ERROS"
  [ $(( CONCLUIDOS + ERROS )) -ge "$ACEITOS" ] && break
  [ "$DECORRIDO" -ge "$LIMITE" ] && { echo "Tempo limite de ${LIMITE}s excedido"; break; }
  sleep 3
done

TOTAL=$(( $(date +%s) - INICIO ))
echo '=== RESULTADO ==='
echo "Enviados: $N | Aceitos: $ACEITOS | Concluidos: $CONCLUIDOS | Erros: $ERROS | Tempo total: ${TOTAL}s"
[ "$TOTAL" -gt 0 ] && echo "Vazao: $(( CONCLUIDOS * 60 / TOTAL )) videos por minuto"
echo '--- videos processados por worker'
docker compose logs worker --since "$LOGSINCE" 2>/dev/null | grep 'frame(s) em' | cut -d'|' -f1 | sort | uniq -c
if [ "$CONCLUIDOS" -eq "$N" ]; then
  echo 'NENHUM VIDEO PERDIDO'
else
  echo "ATENCAO: $(( N - CONCLUIDOS )) video(s) nao concluido(s)"
  exit 1
fi
