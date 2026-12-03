# ADR 0005 - Atualização de status por UPDATE condicional

- Status: aceito

## Contexto

Os eventos de status chegam pelo RabbitMQ e podem vir duplicados, fora de ordem (por exemplo, `video.processado` antes de `video.processando`) ou ser tratados por várias réplicas ao mesmo tempo.

## Decisão

Cada transição é um `UPDATE` com condição sobre o estado atual (`ExecuteUpdateAsync`): `Processando` só sai de `Pendente`; `Concluido` e `Erro` só saem de `Pendente` ou `Processando`. O repositório informa se alguma linha mudou, e um evento que não se aplica não altera nada.

## Consequências

A atualização é atômica e idempotente, sem leitura prévia nem bloqueio explícito. As regras de transição existem duas vezes: no domínio (`Video`) e no repositório. Testes de integração com PostgreSQL real cobrem a repetição, a ordem trocada e 8 conclusões simultâneas, das quais só uma vence.
