# FIAP X - Sistema de Processamento de Vídeos

[![CI](https://github.com/Hackaton-Postech/fiap-video-processing/actions/workflows/ci.yml/badge.svg)](https://github.com/Hackaton-Postech/fiap-video-processing/actions/workflows/ci.yml)
[![CD](https://github.com/Hackaton-Postech/fiap-video-processing/actions/workflows/cd.yml/badge.svg)](https://github.com/Hackaton-Postech/fiap-video-processing/actions/workflows/cd.yml)

Projeto do Hackathon da PosTech FIAP (Fase 5, turma 15SOAT). O usuário envia um vídeo, o sistema extrai **um frame por segundo** e devolve um arquivo `.zip` com as imagens. Roda só com Docker: as imagens prontas ficam no GitHub Container Registry, e o repositório também constrói tudo localmente.

## Como funciona

```mermaid
flowchart LR
  U[Usuário] -->|cadastro e login| AUTH[Auth Service]
  U -->|upload, status e download| API[Video API]
  AUTH --> PGA[(PostgreSQL auth)]
  API --> PGV[(PostgreSQL videos)]
  API --> S3[(SeaweedFS S3)]
  API --> REDIS[(Redis)]
  API -->|outbox| MQ{{RabbitMQ}}
  MQ -->|video.enviado| W[Worker x N]
  W --> S3
  W -->|processando, processado, falhou| MQ
  MQ -->|status| API
  MQ -->|video.falhou| N[Notification]
  N --> MAIL[SMTP / Mailpit]
  PROM[Prometheus] -.-> AUTH & API & W & N & MQ
  GRAF[Grafana] --> PROM
```

Fluxos detalhados, contratos das mensagens, resiliência e segurança: [docs/arquitetura.md](docs/arquitetura.md). Decisões e alternativas descartadas: [docs/adr](docs/adr).

## Serviços e endereços locais

| Serviço | Para que serve | Endereço |
|---|---|---|
| Auth | cadastro, login e emissão do JWT | http://localhost:5001 (Swagger em `/swagger`) |
| Video API | upload, status dos vídeos e download do zip | http://localhost:5002 (Swagger em `/swagger`) |
| Worker | extrai os frames com ffmpeg e gera o zip | sem porta publicada (métricas na 9100, só na rede interna) |
| Notification | e-mail em caso de falha | sem porta publicada |
| RabbitMQ | mensageria | painel em http://localhost:15672 |
| SeaweedFS | armazenamento S3 dos vídeos e dos zips | http://localhost:8333 |
| Mailpit | caixa de e-mail de teste | http://localhost:8025 |
| Prometheus | coleta de métricas | http://localhost:9090 |
| Grafana | painel "FIAP X - Processamento de vídeos" | http://localhost:3000 |

## Requisitos do enunciado e como foram atendidos

| Requisito | Como foi atendido |
|---|---|
| Processar mais de um vídeo ao mesmo tempo | Os Workers consomem a fila do RabbitMQ em paralelo (2 vídeos por réplica, configurável) e escalam com `docker compose up -d --scale worker=3`. Teste de carga (`scripts/carga.sh`): 40 vídeos de 6 s em 36 s com 1 Worker e em 18 s com 3. |
| Em picos, não perder nenhuma requisição | O upload só grava o arquivo e um registro, e responde `202`. A mensagem vai para uma fila durável (quorum) por um outbox transacional, com confirmação de publicação, `ack` manual e fila de mensagens mortas (DLQ). Com um Worker derrubado no meio da carga, 40 de 40 vídeos concluíram. |
| Protegido por usuário e senha | O Auth Service cadastra usuários (senha com BCrypt) e emite um JWT. Todas as rotas `/videos` exigem o token, e um usuário nunca enxerga o vídeo de outro. |
| Listagem do status dos vídeos de um usuário | `GET /videos`, com cache no Redis (30 s) invalidado a cada upload e a cada mudança de status. Estados: `Pendente`, `Processando`, `Concluido` e `Erro`. |
| Notificar o usuário em caso de erro | O Notification Service consome `video.falhou` e envia e-mail. No ambiente local o Mailpit mostra a mensagem em http://localhost:8025. |
| Persistir os dados | PostgreSQL (um banco para o Auth e outro para os vídeos) e SeaweedFS (API S3) para os vídeos e os zips, em volumes do Docker. |
| Arquitetura que permita escalar | Serviços sem estado, fila entre a API e o processamento, Worker escalável na horizontal, cache de leitura e métricas para acompanhar. |
| Versionado no GitHub | Este repositório, com pull requests e a `main` protegida (exige PR e CI verde). |
| Testes que garantam a qualidade | 110 testes (unitários e de integração com PostgreSQL real, via Testcontainers) e 6 testes de ponta a ponta. Cobertura de linhas de 98,5% no código medido, com mínimo de 80% exigido no CI. |
| CI/CD | GitHub Actions: `build-test` (testes e cobertura), `docker-build` (as 4 imagens) e `smoke` (sobe o Compose inteiro e roda os testes de ponta a ponta). O CD publica as imagens no GHCR a cada merge na `main`. |

## Como executar

Pré-requisito: Docker Desktop (ou Docker com Compose v2) e um terminal com `curl` (Git Bash no Windows, Linux ou macOS).

```bash
git clone https://github.com/Hackaton-Postech/fiap-video-processing.git
cd fiap-video-processing
cp .env.example .env
```

O `.env.example` traz credenciais **somente para desenvolvimento local**. Em qualquer outro ambiente, troque todas.

**Opção A - imagens prontas do GHCR (sem build, mais rápido):**

```bash
docker compose -f docker-compose.ghcr.yml up -d --wait
```

**Opção B - construir tudo a partir do código:**

```bash
docker compose up -d --build --wait
```

Para parar, mantendo os dados: `docker compose down`. Para apagar também os dados (bancos, filas e arquivos): `docker compose down -v`.

### Usando o sistema

```bash
# 1) cadastro e login
curl -X POST http://localhost:5001/auth/register -H 'Content-Type: application/json' \
  -d '{"nome":"Maria","email":"maria@exemplo.com","senha":"Senha12345"}'
TOKEN=$(curl -s -X POST http://localhost:5001/auth/login -H 'Content-Type: application/json' \
  -d '{"email":"maria@exemplo.com","senha":"Senha12345"}' | sed -n 's/.*"token":"\([^"]*\)".*/\1/p')

# 2) upload (campo "arquivo"; .mp4 .avi .mov .mkv .webm, até 200 MB)
curl -X POST http://localhost:5002/videos -H "Authorization: Bearer $TOKEN" \
  -F "arquivo=@scripts/amostra.mp4;type=video/mp4"

# 3) status dos vídeos do usuário
curl -H "Authorization: Bearer $TOKEN" http://localhost:5002/videos

# 4) download do zip (quando o status for Concluido)
curl -H "Authorization: Bearer $TOKEN" -o frames.zip http://localhost:5002/videos/<ID>/download
```

Se o processamento falhar (por exemplo, um arquivo que não é um vídeo), o status vira `Erro` com o motivo, e um e-mail chega no Mailpit (http://localhost:8025).

### Escalando o processamento

```bash
docker compose up -d --scale worker=3
bash scripts/carga.sh 40            # envia 40 vídeos de uma vez e mostra o tempo e a divisão entre os Workers
bash scripts/carga.sh 40 --matar-worker   # derruba um Worker no meio da carga
```

## Testes e qualidade

```bash
dotnet test FiapVideo.sln        # unitários e de integração (os de integração precisam do Docker aberto)
bash scripts/coverage.sh         # testes com cobertura e relatório em coverage-report/index.html
```

Os testes de ponta a ponta usam o sistema no ar (via Compose) e ficam em `scripts/`:

| Script | O que prova |
|---|---|
| `smoke-videos.sh` | login, upload, listagem, erros de validação e a mensagem publicada na fila |
| `smoke-worker.sh` | processamento real: frames extraídos, zip no storage e falha de arquivo inválido |
| `smoke-status.sh` | `Pendente` até `Concluido`, download do zip, `Erro` com motivo e isolamento entre usuários |
| `smoke-notification.sh` | e-mail de falha chegando no Mailpit |
| `smoke-cache.sh` | cache no Redis com validade, invalidação pela mudança de status, disjuntor com o Redis parado e recuperação quando ele volta |
| `smoke-metrics.sh` | Prometheus coletando todos os serviços e painel do Grafana provisionado |
| `carga.sh` | vários vídeos de uma vez, com escala de Workers e queda de um Worker |
| `demo.sh` | roteiro guiado da demonstração em vídeo |

**O que fica fora do cálculo de cobertura** (e por quê). A cobertura de 98,5% mede a lógica de negócio e a persistência. Não entram no cálculo, com justificativa escrita no próprio código (`ExcludeFromCodeCoverage`): os `record` de contrato, as migrations e o `Program.cs`, e a cola de I/O que só roda com serviços reais: consumidores e publicador do RabbitMQ, declaração das filas, extração de frames com ffmpeg, armazenamento S3, envio SMTP, registro de dependências e declaração das métricas. Essa cola é exercitada pelos testes de ponta a ponta acima. A decisão está em [ADR 0009](docs/adr/0009-politica-de-cobertura.md).

## CI/CD

- **CI** (`.github/workflows/ci.yml`), a cada pull request: `build-test` (compila, roda os testes com cobertura e **reprova abaixo de 80%**), `docker-build` (as 4 imagens) e `smoke` (sobe o Compose no GitHub e roda os testes de ponta a ponta).
- **CD** (`.github/workflows/cd.yml`), a cada merge na `main`: constrói e publica as 4 imagens em `ghcr.io/hackaton-postech/fiap-video-<servico>`, com as tags `latest` e o hash do commit.
- A `main` só recebe código por pull request com o `build-test` verde.

## Observabilidade

Cada serviço expõe métricas no formato Prometheus: as APIs em `/metrics`, e o Worker e o Notification na porta 9100 da rede interna. O RabbitMQ usa o plugin `rabbitmq_prometheus`. O Grafana já abre com o painel **FIAP X - Processamento de vídeos** (fila, vídeos por minuto, tempo de processamento, requisições, cache e e-mails de falha). Para ver o painel reagir, rode `bash scripts/carga.sh 40` com ele aberto.

## Estrutura do repositório

| Pasta | Conteúdo |
|---|---|
| `src/Auth`, `src/Videos` | serviços com Clean Architecture (Domain, Application, Infrastructure, Api) e Dockerfile |
| `src/Worker`, `src/Notification` | Worker Services (consumidores) e Dockerfile |
| `tests/` | testes unitários e de integração de cada serviço |
| `scripts/` | testes de ponta a ponta, carga, cobertura e demonstração |
| `scripts/db/` | scripts SQL de criação dos bancos (`auth-init.sql` e `videos-init.sql`) |
| `observability/` | configuração do Prometheus e do Grafana (fonte de dados e painel) |
| `docs/` | arquitetura, decisões (ADRs) e roteiro do vídeo |
| `.github/workflows/` | CI e CD |

## Criação dos bancos e dos recursos

- **Bancos:** as migrations rodam sozinhas na subida (`Database__MigrateOnStartup`). Os mesmos comandos, em SQL idempotente, estão em `scripts/db/auth-init.sql` e `scripts/db/videos-init.sql`, para aplicar à mão com `psql -f`.
- **Demais recursos** (filas, exchanges, bucket, volumes): estão no `docker-compose.yml`. As filas e exchanges são declaradas pelo código, em `RabbitTopology.cs`, e o bucket nasce da variável `S3_BUCKET` do SeaweedFS.

## Solução de problemas

- **O RabbitMQ sai com erro na primeira subida** (`dependency failed to start: container ...rabbitmq... exited (1)`, e o log do RabbitMQ mostra `Error when reading /var/lib/rabbitmq/.erlang.cookie: eacces`). Aconteceu uma vez, na primeira partida depois de `docker compose down -v` (volumes novos), e repetir o mesmo `docker compose up -d --wait` resolveu. A causa não foi identificada (suspeita: permissão do volume recém-criado no Docker Desktop).
- **A primeira partida é lenta.** Com volumes novos, o PostgreSQL pode levar mais de 1 minuto para ficar pronto (o healthcheck espera cerca de 3 minutos) e o Grafana pode levar alguns minutos para responder em http://localhost:3000. O `--wait` do Compose espera pelos bancos, mas não pelo Grafana.
- **`unauthorized` ao baixar as imagens do GHCR:** as imagens são públicas. Se o erro aparecer, é uma credencial antiga salva no Docker: rode `docker logout ghcr.io` e tente de novo.
- **Porta já em uso:** o sistema usa as portas 5001, 5002, 5672, 15672, 8333, 23646, 8025, 9090 e 3000. Se `docker compose up` acusar `port is already allocated`, encerre o programa que usa a porta.
- **Windows:** os scripts são de bash e rodam no Git Bash. O Docker Desktop precisa estar aberto antes de qualquer comando `docker compose`.

## Limitações conhecidas

- Roda em Docker Compose, na máquina local: não há implantação em Kubernetes nem em nuvem ([ADR 0002](docs/adr/0002-docker-compose-sem-kubernetes-e-sem-nuvem.md)). A escalabilidade é demonstrada com réplicas do Worker, e não com capacidade real de vários servidores.
- Cada banco, o RabbitMQ, o Redis e o storage têm uma única instância.
- Com o Redis parado, a API continua respondendo: um disjuntor ignora o cache por 15 s depois de uma falha, então só a primeira requisição espera o tempo limite de conexão do Redis (1 s, configurado). Enquanto o disjuntor está aberto, as invalidações são ignoradas, e a listagem pode ficar desatualizada por até 30 s (a validade da entrada). Depois da janela, uma única requisição testa o Redis de novo.
- O JWT usa um segredo compartilhado entre os serviços (HS256). Não há HTTPS, API gateway, limite de requisições nem varredura de vírus nos arquivos.
- `/metrics` e o Grafana (acesso anônimo como visualizador) não têm autenticação: foi uma escolha para a demonstração local.
- As imagens do Prometheus, do Grafana, do SeaweedFS e do Mailpit usam a tag `latest`.
- A entrega das mensagens é "pelo menos uma vez": os consumidores toleram duplicatas, mas um e-mail de falha pode, em casos raros, ser enviado duas vezes.
