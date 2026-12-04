using System.Text.Json;
using FiapVideo.Videos.Application;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;

namespace FiapVideo.Videos.Infrastructure;

// Qualquer falha do cache (Redis fora do ar, dado corrompido) vira aviso no log e a API segue pelo banco.
// Disjuntor: depois de uma falha de conexao, o cache e ignorado por 15 s, para a API nao esperar o tempo
// limite do Redis a cada requisicao. Terminada a janela, uma unica requisicao testa o Redis de novo: se
// funcionar, o circuito fecha; se falhar, a janela reabre. As invalidacoes ignoradas com o circuito aberto
// deixam a lista desatualizada por no maximo a validade da entrada (30 s).
public class RedisVideoListCache(
    IDistributedCache cache,
    ILogger<RedisVideoListCache> logger,
    TimeProvider? relogio = null) : IVideoListCache
{
    public static readonly TimeSpan JanelaDoDisjuntor = TimeSpan.FromSeconds(15);

    private static readonly DistributedCacheEntryOptions Validade = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30)
    };

    private readonly TimeProvider _relogio = relogio ?? TimeProvider.System;

    // 0 = circuito fechado. Senao, e o instante (UTC, em ticks) a partir do qual o Redis pode ser testado.
    private long _abertoAteTicks;

    private static string Chave(Guid usuarioId) => $"videos:lista:{usuarioId:N}";

    public async Task<IReadOnlyList<VideoResponse>?> ObterAsync(Guid usuarioId, CancellationToken ct)
    {
        if (!PodeUsarRedis())
        {
            Metricas.CacheDaLista.WithLabels("circuito_aberto").Inc();
            return null;
        }

        string? json;
        try
        {
            json = await cache.GetStringAsync(Chave(usuarioId), ct);
            FecharCircuito();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            AbrirCircuito();
            Metricas.CacheDaLista.WithLabels("erro").Inc();
            logger.LogWarning(ex, "Cache indisponível ao ler a lista do usuário {UsuarioId}. Usando o banco e ignorando o cache por {Janela} s.",
                usuarioId, JanelaDoDisjuntor.TotalSeconds);
            return null;
        }

        if (json is null)
        {
            Metricas.CacheDaLista.WithLabels("miss").Inc();
            logger.LogInformation("Lista de vídeos do usuário {UsuarioId}: cache MISS.", usuarioId);
            return null;
        }

        try
        {
            var lista = JsonSerializer.Deserialize<List<VideoResponse>>(json, OutboxJson.Options);
            Metricas.CacheDaLista.WithLabels("hit").Inc();
            logger.LogInformation("Lista de vídeos do usuário {UsuarioId}: cache HIT.", usuarioId);
            return lista;
        }
        catch (JsonException ex)
        {
            Metricas.CacheDaLista.WithLabels("erro").Inc();
            logger.LogWarning(ex, "Entrada corrompida no cache do usuário {UsuarioId}. Usando o banco.", usuarioId);
            return null;
        }
    }

    public async Task GravarAsync(Guid usuarioId, IReadOnlyList<VideoResponse> lista, CancellationToken ct)
    {
        if (!PodeUsarRedis()) return;

        try
        {
            var json = JsonSerializer.Serialize(lista, OutboxJson.Options);
            await cache.SetStringAsync(Chave(usuarioId), json, Validade, ct);
            FecharCircuito();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            AbrirCircuito();
            logger.LogWarning(ex, "Cache indisponível ao gravar a lista do usuário {UsuarioId}.", usuarioId);
        }
    }

    public async Task InvalidarAsync(Guid usuarioId, CancellationToken ct)
    {
        if (!PodeUsarRedis()) return;

        try
        {
            await cache.RemoveAsync(Chave(usuarioId), ct);
            FecharCircuito();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            AbrirCircuito();
            logger.LogWarning(ex, "Cache indisponível ao invalidar a lista do usuário {UsuarioId}.", usuarioId);
        }
    }

    private bool PodeUsarRedis()
    {
        var ate = Interlocked.Read(ref _abertoAteTicks);
        if (ate == 0) return true;

        var agora = _relogio.GetUtcNow().UtcTicks;
        if (agora < ate) return false;

        // Janela terminada: so uma requisicao ganha o direito de testar o Redis.
        return Interlocked.CompareExchange(ref _abertoAteTicks, agora + JanelaDoDisjuntor.Ticks, ate) == ate;
    }

    private void AbrirCircuito() =>
        Interlocked.Exchange(ref _abertoAteTicks, _relogio.GetUtcNow().UtcTicks + JanelaDoDisjuntor.Ticks);

    private void FecharCircuito() =>
        Interlocked.Exchange(ref _abertoAteTicks, 0);
}
