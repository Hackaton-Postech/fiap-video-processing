using FiapVideo.Videos.Application;
using FiapVideo.Videos.Infrastructure;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FiapVideo.Videos.IntegrationTests;

// Relogio controlado pelo teste: permite "esperar" os 15 s do disjuntor sem esperar de verdade.
public class RelogioFalso : TimeProvider
{
    private DateTimeOffset _agora = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _agora;

    public void Avancar(TimeSpan tempo) => _agora += tempo;
}

// Cache que pode ser "quebrado" e "consertado" durante o teste, e que conta quantas vezes foi chamado.
public class CacheInstavel : IDistributedCache
{
    private readonly MemoryDistributedCache _interno = new(Options.Create(new MemoryDistributedCacheOptions()));

    public bool Quebrado { get; set; }
    public int Chamadas { get; private set; }

    private void Registrar()
    {
        Chamadas++;
        if (Quebrado) throw new InvalidOperationException("Redis indisponível.");
    }

    public byte[]? Get(string key) { Registrar(); return _interno.Get(key); }
    public Task<byte[]?> GetAsync(string key, CancellationToken token = default) { Registrar(); return _interno.GetAsync(key, token); }
    public void Refresh(string key) { Registrar(); _interno.Refresh(key); }
    public Task RefreshAsync(string key, CancellationToken token = default) { Registrar(); return _interno.RefreshAsync(key, token); }
    public void Remove(string key) { Registrar(); _interno.Remove(key); }
    public Task RemoveAsync(string key, CancellationToken token = default) { Registrar(); return _interno.RemoveAsync(key, token); }
    public void Set(string key, byte[] value, DistributedCacheEntryOptions options) { Registrar(); _interno.Set(key, value, options); }
    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) { Registrar(); return _interno.SetAsync(key, value, options, token); }
}

public class RedisDisjuntorTests
{
    private static readonly Guid Usuario = Guid.NewGuid();

    private readonly RelogioFalso _relogio = new();
    private readonly CacheInstavel _cache = new();
    private readonly RedisVideoListCache _sut;

    public RedisDisjuntorTests()
    {
        _sut = new RedisVideoListCache(_cache, NullLogger<RedisVideoListCache>.Instance, _relogio);
    }

    private static List<VideoResponse> Lista() =>
        new() { new VideoResponse(Guid.NewGuid(), "a.mp4", "Concluido", null, DateTime.UtcNow, DateTime.UtcNow, true) };

    [Fact]
    public async Task PrimeiraFalha_AbreOCircuitoENadaMaisChamaOCache()
    {
        _cache.Quebrado = true;

        Assert.Null(await _sut.ObterAsync(Usuario, CancellationToken.None));
        Assert.Equal(1, _cache.Chamadas);

        await _sut.GravarAsync(Usuario, Lista(), CancellationToken.None);
        await _sut.InvalidarAsync(Usuario, CancellationToken.None);
        Assert.Null(await _sut.ObterAsync(Usuario, CancellationToken.None));

        Assert.Equal(1, _cache.Chamadas);
    }

    [Fact]
    public async Task AntesDoFimDaJanela_ContinuaIgnorandoOCache()
    {
        _cache.Quebrado = true;
        await _sut.ObterAsync(Usuario, CancellationToken.None);

        _relogio.Avancar(TimeSpan.FromSeconds(14));
        await _sut.ObterAsync(Usuario, CancellationToken.None);

        Assert.Equal(1, _cache.Chamadas);
    }

    [Fact]
    public async Task AposAJanela_FazUmaUnicaTentativaDeTeste()
    {
        _cache.Quebrado = true;
        await _sut.ObterAsync(Usuario, CancellationToken.None);

        _relogio.Avancar(TimeSpan.FromSeconds(16));
        await _sut.ObterAsync(Usuario, CancellationToken.None);
        Assert.Equal(2, _cache.Chamadas);

        // A tentativa falhou: a janela reabre e as chamadas seguintes voltam a ser ignoradas.
        await _sut.ObterAsync(Usuario, CancellationToken.None);
        await _sut.GravarAsync(Usuario, Lista(), CancellationToken.None);
        Assert.Equal(2, _cache.Chamadas);
    }

    [Fact]
    public async Task RedisVolta_AposATentativaDeTeste_FechaOCircuito()
    {
        _cache.Quebrado = true;
        await _sut.ObterAsync(Usuario, CancellationToken.None);

        _relogio.Avancar(TimeSpan.FromSeconds(16));
        _cache.Quebrado = false;

        Assert.Null(await _sut.ObterAsync(Usuario, CancellationToken.None));
        await _sut.GravarAsync(Usuario, Lista(), CancellationToken.None);
        Assert.NotNull(await _sut.ObterAsync(Usuario, CancellationToken.None));
    }

    [Fact]
    public async Task RedisJaVoltou_MasAJanelaNaoTerminou_ContinuaIgnorandoOCache()
    {
        _cache.Quebrado = true;
        await _sut.ObterAsync(Usuario, CancellationToken.None);
        _cache.Quebrado = false;

        await _sut.GravarAsync(Usuario, Lista(), CancellationToken.None);

        Assert.Null(await _sut.ObterAsync(Usuario, CancellationToken.None));
        Assert.Equal(1, _cache.Chamadas);
    }

    [Fact]
    public async Task DadoCorrompido_NaoAbreOCircuito()
    {
        await _cache.SetStringAsync($"videos:lista:{Usuario:N}", "{isto nao e json");
        var antes = _cache.Chamadas;

        Assert.Null(await _sut.ObterAsync(Usuario, CancellationToken.None));
        await _sut.GravarAsync(Usuario, Lista(), CancellationToken.None);
        Assert.NotNull(await _sut.ObterAsync(Usuario, CancellationToken.None));

        // leitura, gravacao e leitura: nenhuma foi ignorada.
        Assert.Equal(3, _cache.Chamadas - antes);
    }
}
