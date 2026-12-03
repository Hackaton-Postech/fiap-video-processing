# Roteiro do vídeo (limite do enunciado: 10 minutos)

Duração prevista: **9 min 30 s**. O enunciado pede: documentação, arquitetura escolhida e o projeto funcionando.

## Antes de gravar

- Baixe as imagens antes (`docker compose -f docker-compose.ghcr.yml pull`): o download não pode aparecer no vídeo.
- Comece do zero: `docker compose -f docker-compose.ghcr.yml down -v` e depois `up -d --wait`.
- Deixe abertas, em abas: o README no GitHub, `docs/arquitetura.md`, a página Actions, o painel do RabbitMQ (15672), o Mailpit (8025) com a caixa vazia (**Delete all**), o Grafana (3000) e um terminal na raiz do repositório.
- Ensaie com o cronômetro. O `scripts/demo.sh` espera um Enter em cada passo.

## Linha do tempo

| Tempo | O que mostrar | Tela |
|---|---|---|
| 0:00-1:00 | **Abertura.** O problema, os 5 requisitos funcionais e os requisitos técnicos do PDF, e a tabela "Requisitos e como foram atendidos". | README no GitHub |
| 1:00-3:00 | **Arquitetura.** Diagrama de componentes; o caminho de um vídeo (upload, `202`, outbox, fila, Worker, status); por que a fila e o outbox garantem que nenhuma requisição se perde; a DLQ; duas decisões (SeaweedFS no lugar do MinIO e Docker Compose no lugar de Kubernetes). | `docs/arquitetura.md` e a pasta `docs/adr` |
| 3:00-4:00 | **Repositório e qualidade.** Pull requests com os checks, os 3 jobs do CI, o resumo de cobertura e o CD publicando as imagens no GHCR. | GitHub: Pull requests e Actions |
| 4:00-7:00 | **Demonstração.** Sistema no ar (`docker compose ps`); `bash scripts/demo.sh`: cadastro e login, API recusando sem token, upload, status de `Pendente` a `Concluido`, download do zip, arquivo inválido gerando `Erro` e o e-mail chegando no Mailpit. | Terminal e Mailpit |
| 7:00-8:30 | **Pico e escala.** Grafana e painel do RabbitMQ abertos; `bash scripts/carga.sh 40` com 1 Worker (cerca de 36 s no ensaio) e depois com `--scale worker=3` (cerca de 18 s); derrubar um Worker no meio (`--matar-worker`) e mostrar que os 40 vídeos concluem. | Terminal, Grafana e RabbitMQ |
| 8:30-9:30 | **Encerramento.** O que foi entregue, as limitações (Compose local, instância única de cada peça, listagem lenta com o Redis parado) e os próximos passos (Kubernetes, nuvem e disjuntor do Redis). | README, seção Limitações |

## Entregáveis do enunciado

| Item | Onde está |
|---|---|
| Documentação da arquitetura | `docs/arquitetura.md`, `docs/adr/` e `README.md` |
| Script de criação do banco e dos recursos | `scripts/db/*.sql` e `docker-compose.yml` |
| Link do GitHub | https://github.com/Hackaton-Postech/fiap-video-processing |
| Vídeo de até 10 minutos | link do vídeo (preencher depois de gravar) |
