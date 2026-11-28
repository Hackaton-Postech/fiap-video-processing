using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace FiapVideo.Notification;

[ExcludeFromCodeCoverage]
public record VideoFalhou(
    Guid VideoId, Guid UsuarioId, string Email, string Nome, string NomeOriginal,
    string Mensagem, DateTime EmUtc);

public static class RoutingKeys
{
    public const string VideoFalhou = "video.falhou";
}

[ExcludeFromCodeCoverage]
public static class JsonConfig
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
