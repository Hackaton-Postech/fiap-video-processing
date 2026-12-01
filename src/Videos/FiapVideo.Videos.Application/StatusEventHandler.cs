using System.Text.Json;

namespace FiapVideo.Videos.Application;

public enum ResultadoStatus
{
    Alterado,
    SemEfeito,
    EventoDesconhecido
}

// Traduz os eventos publicados pelo Worker em transições de status.
// Toda a decisão fica aqui, testável sem RabbitMQ. O consumidor só cuida da conexão e da confirmação.
public class StatusEventHandler(IVideoRepository repositorio, IVideoListCache cache)
{
    private const string Processando = "video.processando";
    private const string Processado = "video.processado";
    private const string Falhou = "video.falhou";

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<ResultadoStatus> AplicarAsync(
        string routingKey, ReadOnlyMemory<byte> corpo, CancellationToken ct = default)
    {
        Guid videoId;
        bool alterou;
        switch (routingKey)
        {
            case Processando:
            {
                var evento = Ler<VideoProcessando>(corpo);
                videoId = Exigir(evento.VideoId);
                alterou = await repositorio.MarcarProcessandoAsync(videoId, ct);
                break;
            }
            case Processado:
            {
                var evento = Ler<VideoProcessado>(corpo);
                if (string.IsNullOrWhiteSpace(evento.ChaveZip))
                    throw new EventoInvalidoException("O evento não informa a chave do zip.");
                videoId = Exigir(evento.VideoId);
                alterou = await repositorio.MarcarConcluidoAsync(videoId, evento.ChaveZip, ct);
                break;
            }
            case Falhou:
            {
                var evento = Ler<VideoFalhou>(corpo);
                videoId = Exigir(evento.VideoId);
                alterou = await repositorio.MarcarFalhaAsync(videoId, evento.Mensagem, ct);
                break;
            }
            default:
                return ResultadoStatus.EventoDesconhecido;
        }

        if (!alterou) return ResultadoStatus.SemEfeito;

        // A listagem do dono do vídeo ficou desatualizada: apaga a entrada dele no cache.
        var video = await repositorio.ObterPorIdAsync(videoId, ct);
        if (video is not null) await cache.InvalidarAsync(video.UsuarioId, ct);
        return ResultadoStatus.Alterado;
    }

    private static T Ler<T>(ReadOnlyMemory<byte> corpo) where T : class =>
        JsonSerializer.Deserialize<T>(corpo.Span, JsonOptions)
        ?? throw new EventoInvalidoException("O corpo do evento está vazio.");

    private static Guid Exigir(Guid videoId) =>
        videoId == Guid.Empty ? throw new EventoInvalidoException("O evento não informa o vídeo.") : videoId;
}
