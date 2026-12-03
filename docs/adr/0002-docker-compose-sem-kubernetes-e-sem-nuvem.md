# ADR 0002 - Docker Compose, sem Kubernetes e sem nuvem

- Status: aceito

## Contexto

O enunciado aceita Docker com Kubernetes ou Docker Compose. Na fase anterior, o AWS Academy mostrou-se arriscado para um vídeo de demonstração: as credenciais expiram em cerca de 4 horas e o laboratório remove recursos entre sessões.

## Decisão

Executar tudo localmente com Docker Compose. O CD publica as imagens no GHCR, e há um arquivo de Compose que usa essas imagens, sem build. Não há implantação em Kubernetes nem em nuvem.

## Consequências

O sistema sobe com um comando, sem custo e sem credenciais que expiram. A escalabilidade é demonstrada com réplicas do Worker (`--scale`), e não com capacidade real de vários servidores. Migrar para a nuvem exigiria trocar PostgreSQL, RabbitMQ, storage e cache por serviços gerenciados, e o código já usa variáveis de ambiente e um SDK S3 de endereço configurável.
