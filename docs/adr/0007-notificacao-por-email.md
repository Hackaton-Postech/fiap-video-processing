# ADR 0007 - Notificação por e-mail com MailKit e Mailpit

- Status: aceito

## Contexto

O usuário deve ser avisado quando o processamento falha. O enunciado aceita e-mail ou outro meio. O e-mail precisa ser demonstrável sem depender de um provedor externo ou de credenciais.

## Decisão

Um serviço próprio consome `video.falhou` e envia o e-mail com o MailKit, por SMTP configurável. No ambiente local, o Mailpit recebe as mensagens e as mostra numa caixa de entrada web. O e-mail e o nome do usuário viajam nos eventos, para o serviço não consultar o Auth. Quebras de linha e outros caracteres de controle são removidos do assunto.

## Consequências

Demonstração simples e sem credenciais, e o mesmo código serve a um SMTP real (com TLS e usuário). Não há reenvio para um destinatário inválido: ele é descartado com um aviso. Se o SMTP cair, a mensagem é reenfileirada e, após 5 entregas, vai para a DLQ.
