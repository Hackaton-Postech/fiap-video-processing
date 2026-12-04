# Arquitetura

## 1. Visão geral

O sistema recebe vídeos, extrai um frame por segundo de cada um e devolve um `.zip` com as imagens. O trabalho pesado fica fora do caminho da requisição: a API só guarda o arquivo e registra o pedido, e uma fila entrega o processamento a Workers que podem ser replicados.

| Componente | Tecnologia | Responsabilidade |
|---|---|---|
| Auth Service | .NET 8, PostgreSQL | cadastro, login (BCrypt) e emissão do JWT |
| Video API | .NET 8, PostgreSQL, Redis | upload, status, download, outbox e consumo dos eventos de status |
| Worker | .NET 8, ffmpeg | consome `video.enviado`, extrai os frames, gera o zip e publica o resultado |
| Notification | .NET 8, MailKit | consome `video.falhou` e envia o e-mail |
| RabbitMQ | RabbitMQ 4 | mensageria (exchange tópico, filas quorum e DLQ) |
| SeaweedFS | API S3 | armazenamento dos vídeos originais e dos zips |
| Redis | Redis 7 | cache da listagem de vídeos por usuário |
| Prometheus e Grafana | Prometheus, Grafana | métricas e painel |
| Mailpit | Mailpit | servidor SMTP de teste, com caixa de entrada web |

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

Cada serviço é uma pasta em `src/` (monorepo, [ADR 0001](adr/0001-monorepo-e-clean-architecture.md)). Auth e Videos seguem Clean Architecture (Domain, Application, Infrastructure e Api). A lógica de decisão do Worker, do Notification e do consumo de status fica em classes sem dependência de I/O (`VideoProcessor`, `NotificacaoFalha` e `StatusEventHandler`), o que permite testá-la sem RabbitMQ.

## 2. Fluxo principal: do upload ao download

```mermaid
sequenceDiagram
  actor U as Usuário
  participant A as Auth
  participant V as Video API
  participant S as Storage (S3)
  participant D as PostgreSQL
  participant Q as RabbitMQ
  participant W as Worker
  U->>A: POST /auth/login
  A-->>U: JWT
  U->>V: POST /videos (arquivo + JWT)
  V->>S: grava o vídeo original
  V->>D: grava o vídeo (Pendente) e a mensagem do outbox, na mesma transação
  V-->>U: 202 Accepted (id do vídeo)
  V->>Q: publica video.enviado (outbox, com confirmação)
  Q->>W: entrega video.enviado
  W->>Q: video.processando
  W->>S: baixa o vídeo, extrai os frames (ffmpeg) e grava o frames.zip
  W->>Q: video.processado
  W->>Q: ack da mensagem de trabalho
  Q->>V: eventos de status
  V->>D: atualiza o status (UPDATE condicional)
  U->>V: GET /videos
  V-->>U: Concluido
  U->>V: GET /videos/{id}/download
  V->>S: lê o frames.zip
  V-->>U: arquivo .zip
```

## 3. Fluxo de falha

Quando o ffmpeg rejeita o arquivo, a falha é definitiva: o Worker publica `video.falhou` e confirma a mensagem de trabalho (reenviar o mesmo arquivo não adiantaria). A Video API marca o vídeo como `Erro` e o Notification avisa o usuário.

```mermaid
sequenceDiagram
  actor U as Usuário
  participant W as Worker
  participant Q as RabbitMQ
  participant V as Video API
  participant N as Notification
  W->>W: ffmpeg rejeita o arquivo
  W->>Q: video.falhou (com o motivo)
  W->>Q: ack da mensagem de trabalho
  Q->>V: video.falhou
  V->>V: status = Erro, com a mensagem
  Q->>N: video.falhou
  N->>U: e-mail "Falha ao processar o vídeo"
```

## 4. Mensageria

Exchange `video.events` (tópico, durável). A declaração das filas está em `RabbitTopology.cs`, igual na Video API, no Worker e no Notification (a API também declara as filas no início para que nenhum evento se perca enquanto um consumidor está fora do ar).

| Fila | Routing keys ligadas | Consumidor | DLQ |
|---|---|---|---|
| `video.processar` | `video.enviado` | Worker | `video.processar.dlq` |
| `video.status` | `video.processando`, `video.processado`, `video.falhou` | Video API | `video.status.dlq` |
| `video.notificacao` | `video.falhou` | Notification | `video.notificacao.dlq` |

As filas são do tipo quorum, com `x-delivery-limit` 5: uma mensagem entregue 5 vezes sem confirmação vai para a DLQ (pela exchange `video.dlx`). Mensagens publicadas são persistentes, com confirmação do broker.

Contratos (JSON em camelCase). Cada serviço declara o seu próprio contrato, sem referência de projeto entre eles:

| Evento | Campos |
|---|---|
| `video.enviado` | `videoId`, `usuarioId`, `email`, `nome`, `chaveOriginal`, `nomeOriginal`, `enviadoEmUtc` |
| `video.processando` | `videoId`, `emUtc` |
| `video.processado` | `videoId`, `usuarioId`, `email`, `nome`, `nomeOriginal`, `chaveZip`, `totalFrames`, `emUtc` |
| `video.falhou` | `videoId`, `usuarioId`, `email`, `nome`, `nomeOriginal`, `mensagem`, `emUtc` |

O e-mail e o nome do usuário viajam nos eventos para que o Notification não precise consultar o Auth.

## 5. Dados

- **Auth** (`scripts/db/auth-init.sql`): tabela `usuarios`, com e-mail único.
- **Videos** (`scripts/db/videos-init.sql`): tabela `videos` (dono, nome, chave do original, chave do zip, tamanho, status, mensagem de erro e datas) e tabela `outbox_messages` (tipo, conteúdo, data de publicação, tentativas e último erro).
- **Storage** (bucket `videos`): `{usuarioId}/{videoId}/original.<extensão>` e `{usuarioId}/{videoId}/frames.zip`.
- **Redis**: chave `fiapvideo:videos:lista:{usuarioId}`, com validade de 30 s.

## 6. Resiliência

| Situação | O que acontece |
|---|---|
| Pico de uploads | A API só grava o arquivo, o registro e a mensagem do outbox, e responde `202`. A fila durável absorve o pico e os Workers drenam no seu ritmo. |
| RabbitMQ fora do ar | As mensagens ficam no outbox (até 10 tentativas) e são publicadas quando o broker voltar. |
| Worker cai no meio de um vídeo | A mensagem sem `ack` volta para a fila e outro Worker a processa. No teste de carga, com um Worker derrubado, 40 de 40 vídeos concluíram. |
| Falha técnica no Worker (storage ou rede) | Até 3 tentativas, com pausa. Depois, `video.falhou`. |
| Arquivo inválido | Falha definitiva: `video.falhou` na primeira tentativa. |
| Mensagem ilegível | `nack` sem reenfileirar: vai para a DLQ. |
| Evento duplicado ou fora de ordem | O status muda por `UPDATE` condicional ao estado atual, atômico e idempotente. Um evento que não se aplica não altera nada ([ADR 0005](adr/0005-status-por-update-condicional.md)). |
| Redis fora do ar | A API segue pelo banco. Um disjuntor ignora o cache por 15 s depois de uma falha, então só a primeira requisição espera o tempo limite de conexão (1 s, configurado). Depois da janela, uma única requisição testa o Redis de novo. As invalidações ignoradas nesse período podem deixar a listagem desatualizada por até 30 s. |
| SMTP fora do ar | O Notification reenfileira com pausa de 5 s e, após 5 entregas, a mensagem vai para a DLQ. |
| PostgreSQL lento na partida | O healthcheck tolera cerca de 3 minutos (`start_period` e `retries`), e o `stop_grace_period` de 60 s evita encerrar o banco à força. |

A entrega das mensagens é "pelo menos uma vez": se o processo cair entre publicar e marcar como publicado, a mensagem pode sair duas vezes. Por isso todos os consumidores toleram duplicatas.

## 7. Segurança

- Senhas guardadas com BCrypt (fator 11), mínimo de 8 caracteres. E-mails normalizados em minúsculas, com índice único.
- JWT assinado com HS256 (segredo vindo do `.env`, nunca commitado), expiração de 60 minutos, validado em cada serviço. Sem token a API responde `401`.
- Isolamento entre usuários: o vídeo de outro usuário responde `404`, sem revelar que existe.
- Upload limitado a 200 MB e às extensões `.mp4`, `.avi`, `.mov`, `.mkv` e `.webm`. O nome do arquivo é reduzido ao nome base (sem caminho).
- No e-mail de falha, os caracteres de controle são removidos do assunto, para impedir injeção de cabeçalhos.
- Limitações: segredo compartilhado entre os serviços, sem HTTPS, sem limite de requisições e `/metrics` sem autenticação (ambiente local de demonstração).

## 8. Escalabilidade

Tudo é sem estado, exceto os dados: Auth, Video API, Worker e Notification podem ter várias réplicas (o JWT é validado em cada uma, e o arquivo vive no storage). O gargalo do sistema é o processamento, e ele escala com `docker compose up -d --scale worker=N`: o DNS do serviço devolve todas as réplicas, o RabbitMQ distribui as mensagens e o Prometheus passa a coletar de todas.

Medido no teste de carga (`scripts/carga.sh 40`, vídeos de 6 s, na mesma máquina que roda tudo): 36 s com 1 Worker contra 18 s com 3, ganho de cerca de 2 vezes. Como os serviços compartilham a máquina, o resultado não representa o ganho com servidores separados. Os pontos únicos são os bancos, o RabbitMQ, o Redis e o storage.

## 9. Observabilidade

As APIs expõem `/metrics` (requisições, latência, vídeos enviados, eventos de status e cache). O Worker e o Notification expõem métricas na porta 9100 da rede interna (vídeos tratados por resultado, duração do processamento e e-mails). O RabbitMQ publica as suas pelo plugin `rabbitmq_prometheus`, inclusive a profundidade de cada fila. O Prometheus coleta a cada 5 s, e o painel do Grafana (`observability/grafana/dashboards/fiap-video.json`) é carregado automaticamente.

## 10. Implantação

Docker Compose, em duas formas ([ADR 0002](adr/0002-docker-compose-sem-kubernetes-e-sem-nuvem.md) e [ADR 0010](adr/0010-ci-cd-com-github-actions-e-ghcr.md)): `docker-compose.yml` (constrói do código, usado em desenvolvimento e no CI) e `docker-compose.ghcr.yml` (usa as imagens publicadas pelo CD). Os dois precisam ser mantidos iguais na infraestrutura e nas variáveis de ambiente. Uma implantação em nuvem trocaria cada peça por um serviço gerenciado (RDS, Amazon MQ, S3, ElastiCache), e o código já lê tudo de variáveis de ambiente e fala com o storage por um SDK S3 de endereço configurável.
