# ADR 0010 - CI/CD com GitHub Actions e imagens no GHCR

- Status: aceito

## Contexto

O enunciado exige CI/CD. Como o sistema roda em Docker Compose, o resultado de um deploy contínuo é uma imagem publicada e a prova de que o sistema sobe do zero.

## Decisão

O CI roda em cada pull request: `build-test` (testes com cobertura e mínimo de 80%), `docker-build` (as 4 imagens) e `smoke` (sobe o Compose no GitHub e roda os testes de ponta a ponta). A `main` só aceita pull requests com o `build-test` verde. O CD, a cada merge na `main`, constrói e publica as imagens no GHCR (`latest` e hash do commit), usando o `docker` direto, sem as actions de terceiros do Docker, para depender de menos versões. As imagens são públicas.

## Consequências

Quem clonar o repositório sobe tudo sem construir nada (`docker-compose.ghcr.yml`). Não há deploy automático em nenhum ambiente. Os dois arquivos de Compose precisam ser mantidos iguais, e a imagem `latest` muda a cada merge. Os builds não usam cache de camadas.
