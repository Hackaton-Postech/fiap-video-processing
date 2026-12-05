#!/usr/bin/env bash
# Roteiro guiado da demonstracao em video. Uso (com o sistema no ar): bash scripts/demo.sh
# Cada passo espera um Enter. Use PAUSAR=0 para rodar sem pausas.
set -u
cd "$(dirname "$0")/.."
set -a; . ./.env; set +a

AUTH=${AUTH_URL:-http://localhost:5001}
API=${VIDEOS_URL:-http://localhost:5002}
AMOSTRA=${AMOSTRA:-scripts/amostra.mp4}
SENHA='Senha12345'
EMAIL="demo-$RANDOM@exemplo.com"
PAUSAR=${PAUSAR:-1}

passo() { echo; echo "=== $1"; if [ "$PAUSAR" = "1" ]; then read -r -p '(Enter para executar) ' _; fi; return 0; }
campo() { sed -n "s/.*\"$1\":\"\([^\"]*\)\".*/\1/p"; }
espera() {  # $1 = id, $2 = token; espera o status final e imprime a evolucao
  local i status
  for i in $(seq 1 40); do
    status=$(curl -s -H "Authorization: Bearer $2" "$API/videos/$1" | campo status)
    echo "  status: $status"
    if [ "$status" = "Concluido" ] || [ "$status" = "Erro" ]; then return 0; fi
    sleep 1
  done
}

passo '1) Servicos no ar'
docker compose ps --format 'table {{.Service}}\t{{.Status}}'

passo '2) Cadastro e login'
curl -s -X POST "$AUTH/auth/register" -H 'Content-Type: application/json' \
  -d "{\"nome\":\"Demo\",\"email\":\"$EMAIL\",\"senha\":\"$SENHA\"}"; echo
TOKEN=$(curl -s -X POST "$AUTH/auth/login" -H 'Content-Type: application/json' \
  -d "{\"email\":\"$EMAIL\",\"senha\":\"$SENHA\"}" | campo token)
echo "token recebido: ${TOKEN:0:30}..."

passo '3) Sem token a API recusa'
curl -s -o /dev/null -w 'GET /videos sem token: HTTP %{http_code}\n' "$API/videos"

passo '4) Upload de um video'
RESP=$(curl -s -X POST "$API/videos" -H "Authorization: Bearer $TOKEN" -F "arquivo=@$AMOSTRA;type=video/mp4")
echo "$RESP"
ID=$(echo "$RESP" | campo id)

passo '5) Acompanhando o status'
espera "$ID" "$TOKEN"

passo '6) Listagem e download do zip'
curl -s -H "Authorization: Bearer $TOKEN" "$API/videos"; echo
curl -s -o demo-frames.zip -w 'download: HTTP %{http_code}, %{size_download} bytes\n' -H "Authorization: Bearer $TOKEN" "$API/videos/$ID/download"
echo 'arquivo salvo em demo-frames.zip'

passo '7) Arquivo invalido: status Erro e e-mail de falha'
head -c 4096 /dev/urandom > demo-invalido.mp4
RESP=$(curl -s -X POST "$API/videos" -H "Authorization: Bearer $TOKEN" -F 'arquivo=@demo-invalido.mp4;type=video/mp4')
ID2=$(echo "$RESP" | campo id)
espera "$ID2" "$TOKEN"
curl -s -H "Authorization: Bearer $TOKEN" "$API/videos/$ID2" | campo mensagemErro; echo
rm -f demo-invalido.mp4
echo 'Abra http://localhost:8025 para ver o e-mail de falha.'

echo; echo 'Fim da demonstracao.'
