# ADR 0004 - Armazenamento compatível com S3 usando SeaweedFS

- Status: aceito

## Contexto

Vídeos e zips não devem ficar no banco nem no disco de um serviço, para que os Workers possam escalar. O MinIO era a primeira escolha, mas a edição community foi arquivada e as imagens oficiais deixaram de ser publicadas; restavam apenas builds não oficiais de terceiros.

## Decisão

Usar o SeaweedFS, que tem imagem oficial, API S3 e sobe em um único container. O código fala com o storage pelo SDK `AWSSDK.S3` com endereço configurável. As verificações automáticas de checksum do SDK ficam desligadas (`WHEN_REQUIRED`), por precaução com serviços compatíveis.

## Consequências

O mesmo código serve ao SeaweedFS local e ao S3 real, só mudando a configuração. A imagem usa a tag `latest`, sem versão fixada, e o upload usa as configurações padrão do SDK.
