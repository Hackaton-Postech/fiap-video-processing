# ADR 0008 - Observabilidade com Prometheus e Grafana

- Status: aceito

## Contexto

A stack recomendada inclui Prometheus e Grafana, e a demonstração de picos e de escala precisa mostrar o comportamento do sistema ao vivo.

## Decisão

Cada serviço expõe métricas no formato Prometheus (biblioteca `prometheus-net`). As APIs usam `/metrics`; o Worker e o Notification abrem a porta 9100 da rede interna. O RabbitMQ usa o plugin `rabbitmq_prometheus`. O Prometheus descobre todas as réplicas do Worker pelo DNS do serviço. O painel e a fonte de dados do Grafana são carregados de arquivos do repositório.

## Consequências

O painel funciona logo após subir o sistema e acompanha a escala do Worker. As métricas e o Grafana anônimo (visualizador) não têm autenticação, o que vale só para o ambiente local. Um teste de ponta a ponta (`scripts/smoke-metrics.sh`) confere a coleta, as métricas e o painel.
