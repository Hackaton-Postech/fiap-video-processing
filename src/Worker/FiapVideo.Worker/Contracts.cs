using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace FiapVideo.Worker;

[ExcludeFromCodeCoverage]
public record VideoEnviado(
    Guid VideoId, Guid UsuarioId, string Email, string Nome,
    string ChaveOriginal, string NomeOriginal, DateTime EnviadoEmUtc);

[ExcludeFromCodeCoverage]
public record VideoProcessando(Guid VideoId, DateTime EmUtc);

[ExcludeFromCodeCoverage]
public record VideoProcessado(
    Guid VideoId, Guid UsuarioId, string Email, string Nome, string NomeOriginal,
    string ChaveZip, int TotalFrames, DateTime EmUtc);

[ExcludeFromCodeCoverage]
public record VideoFalhou(
    Guid VideoId, Guid UsuarioId, string Email, string Nome, string NomeOriginal,
    string Mensagem, DateTime EmUtc);

public static class RoutingKeys
{
    public const string VideoEnviado = "video.enviado";
    public const string VideoProcessando = "video.processando";
    public const string VideoProcessado = "video.processado";
    public const string VideoFalhou = "video.falhou";
}

[ExcludeFromCodeCoverage]
public static class JsonConfig
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
