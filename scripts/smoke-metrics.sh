#!/usr/bin/env bash
# Teste das metricas: Prometheus coletando todos os servicos, metricas de negocio presentes e painel do Grafana provisionado.
# Rode DEPOIS de gerar trafego (smoke-status, smoke-notification e smoke-cache). Uso: bash scripts/smoke-metrics.sh
set -u
cd "$(dirname "$0")/.."
set -a; . ./.env; set +a

PROM=${PROMETHEUS_URL:-http://localhost:9090}
GRAFANA=${GRAFANA_URL:-http://localhost:3000}
FALHAS=0

ok()    { echo "  OK     - $1"; }
falha() { echo "  FALHA  - $1"; FALHAS=$((FALHAS + 1)); }
fim()   { echo "RESULTADO: $FALHAS falha(s)"; [ "$FALHAS" -eq 0 ]; exit $?; }
consulta() { curl -s -G "$PROM/api/v1/query" --data-urlencode "query=$1"; }

echo '1) Prometheus'
for _ in $(seq 1 30); do curl -sf "$PROM/-/ready" > /dev/null && break; sleep 2; done
if curl -sf "$PROM/-/ready" > /dev/null; then ok 'Prometheus pronto'; else falha 'Prometheus nao ficou pronto'; fim; fi

echo '2) Alvos de coleta'
for job in auth-api videos-api worker notification rabbitmq rabbitmq-filas; do
  achou=0
  for _ in $(seq 1 12); do
    if consulta "up{job=\"$job\"}" | grep -q '"1"\]'; then achou=1; break; fi
    sleep 5
  done
  if [ "$achou" -eq 1 ]; then ok "alvo $job no ar"; else falha "alvo $job fora do ar"; fi
done

echo '3) Metricas com dados'
for m in 'fiapvideo_videos_enviados_total' \
         'fiapvideo_worker_videos_total{resultado="sucesso"}' \
         'fiapvideo_worker_videos_total{resultado="falha"}' \
         'fiapvideo_status_eventos_total' \
         'fiapvideo_notification_emails_total{resultado="enviado"}' \
         'fiapvideo_cache_lista_total' \
         'http_requests_received_total{job="videos-api"}' \
         'rabbitmq_detailed_queue_messages_ready{queue="video.processar"}'; do
  if consulta "$m" | grep -q '"result":\[{'; then ok "metrica presente: $m"; else falha "metrica ausente: $m"; fi
done

echo '4) Expressoes do painel'
for e in 'histogram_quantile(0.95, sum by (le) (rate(fiapvideo_worker_processamento_segundos_bucket[1m])))' \
         'histogram_quantile(0.95, sum by (job, le) (rate(http_request_duration_seconds_bucket[1m])))' \
         'sum by (resultado) (rate(fiapvideo_worker_videos_total[1m])) * 60' \
         'sum by (resultado) (increase(fiapvideo_notification_emails_total[5m]))'; do
  if consulta "$e" | grep -q '"status":"success"'; then ok "expressao valida: ${e:0:60}..."; else falha "expressao invalida: $e"; fi
done

echo '5) Grafana'
for _ in $(seq 1 150); do curl -sf "$GRAFANA/api/health" > /dev/null && break; sleep 2; done
if curl -s "$GRAFANA/api/health" | grep -q '"database": *"ok"'; then ok 'Grafana saudavel'; else falha 'Grafana nao respondeu'; fi
if curl -s -u "admin:$GRAFANA_ADMIN_PASSWORD" "$GRAFANA/api/datasources" | grep -q '"type":"prometheus"'; then ok 'fonte de dados Prometheus provisionada'; else falha 'fonte de dados ausente'; fi
if curl -s -u "admin:$GRAFANA_ADMIN_PASSWORD" -G "$GRAFANA/api/search" --data-urlencode 'query=FIAP' | grep -q 'fiap-video'; then ok 'painel FIAP X provisionado'; else falha 'painel nao encontrado'; fi

fim
