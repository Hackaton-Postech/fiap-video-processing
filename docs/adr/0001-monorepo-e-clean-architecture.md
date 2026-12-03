# ADR 0001 - Monorepo com um serviço por pasta e Clean Architecture

- Status: aceito

## Contexto

O projeto foi feito por uma pessoa, com quatro serviços e prazo curto. Um repositório por serviço, como na fase anterior, multiplicaria a configuração de CI, as regras de branch e os segredos.

## Decisão

Um único repositório, com uma pasta por serviço em `src/` e uma solution (`FiapVideo.sln`). Auth e Videos seguem Clean Architecture (Domain, Application, Infrastructure e Api). Worker e Notification são Worker Services menores, com a lógica de decisão separada do código de I/O. Os serviços não têm referências de projeto entre si: cada um declara o seu próprio contrato das mensagens.

## Consequências

CI único e simples, e mudanças atômicas entre serviços. Em contrapartida, versionamento e implantação ficam acoplados, e a independência entre os serviços depende de disciplina: os contratos de mensagem estão duplicados e precisam evoluir juntos.
