using System.Text.Json;
using FiapVideo.Videos.Application;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;

namespace FiapVideo.Videos.Infrastructure;

// Qualquer falha do cache (Redis fora do ar, dado corrompido) vira aviso no log e a API segue pelo banco.
public class RedisVideoListCache(IDistributedCache cache, ILogger<RedisVideoListCache> logger) : IVideoListCache
{
    private static readonly DistributedCacheEntryOptions Validade = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30)
    };

    private static string Chave(Guid usuarioId) => $"videos:lista:{usuarioId:N}";

    public async Task<IReadOnlyList<VideoResponse>?> ObterAsync(Guid usuarioId, CancellationToken ct)
    {
        try
        {
            var json = await cache.GetStringAsync(Chave(usuarioId), ct);
            if (json is null)
            {
                Metricas.CacheDaLista.WithLabels("miss").Inc();
                logger.LogInformation("Lista de vídeos do usuário {UsuarioId}: cache MISS.", usuarioId);
                return null;
            }

            Metricas.CacheDaLista.WithLabels("hit").Inc();
            logger.LogInformation("Lista de vídeos do usuário {UsuarioId}: cache HIT.", usuarioId);
            return JsonSerializer.Deserialize<List<VideoResponse>>(json, OutboxJson.Options);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Metricas.CacheDaLista.WithLabels("erro").Inc();
            logger.LogWarning(ex, "Cache indisponível ao ler a lista do usuário {UsuarioId}. Usando o banco.", usuarioId);
            return null;
        }
    }

    public async Task GravarAsync(Guid usuarioId, IReadOnlyList<VideoResponse> lista, CancellationToken ct)
    {
        try
        {
            var json = JsonSerializer.Serialize(lista, OutboxJson.Options);
            await cache.SetStringAsync(Chave(usuarioId), json, Validade, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Cache indisponível ao gravar a lista do usuário {UsuarioId}.", usuarioId);
        }
    }

    public async Task InvalidarAsync(Guid usuarioId, CancellationToken ct)
    {
        try
        {
            await cache.RemoveAsync(Chave(usuarioId), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Cache indisponível ao invalidar a lista do usuário {UsuarioId}.", usuarioId);
        }
    }
}
