# ADR 0006 - Cache Redis da listagem com invalidação por evento

- Status: aceito

## Contexto

A listagem de status é a consulta mais repetida, porque os clientes consultam enquanto esperam o processamento. A stack recomendada no enunciado inclui o Redis.

## Decisão

Guardar no Redis a lista de vídeos de cada usuário, com validade de 30 s. A entrada é apagada quando o usuário envia um vídeo e quando um evento muda o status de um vídeo dele. O cache é só de leitura da listagem: o detalhe de um vídeo e o download vão sempre ao banco. Qualquer falha do Redis vira um aviso no log, e a API segue pelo banco.

## Consequências

Menos consultas ao banco, sem listagem desatualizada. Limitação conhecida: com o Redis parado, a listagem leva cerca de 3,5 s por requisição, porque cada operação de cache espera o tempo de conexão antes de falhar. Um disjuntor (circuit breaker) resolveria e não foi implementado.
