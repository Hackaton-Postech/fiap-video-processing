# ADR 0009 - Política de cobertura e exclusões justificadas

- Status: aceito

## Contexto

O enunciado pede testes que garantam a qualidade, sem fixar um percentual. Medir tudo cegamente distorce o número: código de integração com serviços externos só roda de verdade com esses serviços no ar.

## Decisão

A meta é de 80% de linhas, exigida no CI. Entram no cálculo a lógica de negócio e a persistência (testada com PostgreSQL real). Ficam fora, com `ExcludeFromCodeCoverage` e a justificativa escrita no código: os records de contrato, as migrations e o `Program.cs`, e a cola de I/O (consumidores e publicador do RabbitMQ, declaração das filas, extração com ffmpeg, armazenamento S3, envio SMTP, registro de dependências e declaração das métricas). A decisão de cada consumidor foi extraída para classes testáveis (por exemplo, `StatusEventHandler`).

## Consequências

A cobertura medida é de 98,5% de linhas, mas esse número não inclui a cola de I/O, que é exercitada apenas pelos testes de ponta a ponta (`scripts/smoke-*.sh`, rodados no CI). Pontos sem teste automatizado: a repetição técnica do Worker (reenfileirar até 3 vezes) e o tratamento de erros de conexão dos consumidores.
