# ADR 0006 - Cache Redis da listagem com invalidação por evento

- Status: aceito

## Contexto

A listagem de status é a consulta mais repetida, porque os clientes consultam enquanto esperam o processamento. A stack recomendada no enunciado inclui o Redis.

## Decisão

Guardar no Redis a lista de vídeos de cada usuário, com validade de 30 s. A entrada é apagada quando o usuário envia um vídeo e quando um evento muda o status de um vídeo dele. O cache é só de leitura da listagem: o detalhe de um vídeo e o download vão sempre ao banco. Qualquer falha do Redis vira um aviso no log, e a API segue pelo banco. Um disjuntor (circuit breaker) próprio, sem biblioteca externa, ignora o cache por 15 s depois de uma falha; terminada a janela, uma única requisição testa o Redis de novo, e o circuito fecha se ela funcionar.

## Consequências

Menos consultas ao banco, sem listagem desatualizada com o Redis saudável. Com o Redis fora do ar, só a primeira requisição espera o tempo limite de conexão (1 s, configurado), e as seguintes vão direto ao banco. Contrapartida: as invalidações ignoradas enquanto o disjuntor está aberto podem deixar a listagem desatualizada por até 30 s (a validade da entrada). Os testes de integração cobrem o disjuntor com um relógio simulado, e o teste de ponta a ponta (`scripts/smoke-cache.sh`) confere o comportamento com o Redis parado e a recuperação.

Medido no teste de ponta a ponta com o Redis parado: a primeira requisição levou entre 1,0 e 1,4 s e a segunda cerca de 5 ms, contra 3,5 a 3,9 s em todas as requisições antes do disjuntor.
