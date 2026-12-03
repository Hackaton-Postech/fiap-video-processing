# ADR 0003 - RabbitMQ com outbox transacional, confirmação de publicação e DLQ

- Status: aceito

## Contexto

Em picos, nenhuma requisição pode ser perdida. Se a API publicasse direto no broker depois de gravar no banco, uma falha entre as duas operações perderia o pedido ou o deixaria sem processamento.

## Decisão

O upload grava o vídeo e a mensagem na mesma transação do PostgreSQL (outbox). Um serviço em segundo plano publica as mensagens no RabbitMQ, com mensagens persistentes e confirmação do broker, e só então as marca como publicadas. As filas são do tipo quorum, com confirmação manual (`ack`), limite de 5 entregas e fila de mensagens mortas (DLQ). Foi usado o cliente oficial `RabbitMQ.Client`, sem framework por cima.

## Consequências

Nenhum pedido aceito se perde, mesmo com o broker fora do ar. O preço é a entrega pelo menos uma vez: pode haver mensagens duplicadas, e por isso todos os consumidores são idempotentes. Com várias réplicas da API, duas podem publicar a mesma mensagem do outbox (duplicata tolerada, sem uso de bloqueio de linha).
