using FiapVideo.Videos.Application;
using FiapVideo.Videos.Infrastructure;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FiapVideo.Videos.IntegrationTests;

// Cache de mentira que sempre falha, para provar que o Redis fora do ar nao derruba a API.
public class CacheComFalha : IDistributedCache
{
    private static InvalidOperationException Falha() => new("Redis indisponível.");

    public byte[]? Get(string key) => throw Falha();
    public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => throw Falha();
    public void Refresh(string key) => throw Falha();
    public Task RefreshAsync(string key, CancellationToken token = default) => throw Falha();
    public void Remove(string key) => throw Falha();
    public Task RemoveAsync(string key, CancellationToken token = default) => throw Falha();
    public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => throw Falha();
    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) =>
        throw Falha();
}

public class RedisVideoListCacheTests
{
    private static IDistributedCache CacheEmMemoria() =>
        new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));

    private static RedisVideoListCache Novo(IDistributedCache cache) =>
        new(cache, NullLogger<RedisVideoListCache>.Instance);

    private static VideoResponse Resposta(string nome = "a.mp4") =>
        new(Guid.NewGuid(), nome, "Concluido", null, DateTime.UtcNow, DateTime.UtcNow, true);

    [Fact]
    public async Task Gravar_DepoisObter_RetornaAListaGravada()
    {
        var sut = Novo(CacheEmMemoria());
        var usuario = Guid.NewGuid();
        var lista = new List<VideoResponse> { Resposta("a.mp4"), Resposta("b.mp4") };

        await sut.GravarAsync(usuario, lista, CancellationToken.None);
        var lida = await sut.ObterAsync(usuario, CancellationToken.None);

        Assert.NotNull(lida);
        Assert.Equal(lista.Select(v => v.Id), lida!.Select(v => v.Id));
        Assert.Equal("b.mp4", lida[1].NomeOriginal);
    }

    [Fact]
    public async Task Obter_SemEntrada_RetornaNull()
    {
        var sut = Novo(CacheEmMemoria());

        Assert.Null(await sut.ObterAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task Invalidar_RemoveAEntradaDoUsuario()
    {
        var sut = Novo(CacheEmMemoria());
        var usuario = Guid.NewGuid();
        await sut.GravarAsync(usuario, new List<VideoResponse> { Resposta() }, CancellationToken.None);

        await sut.InvalidarAsync(usuario, CancellationToken.None);

        Assert.Null(await sut.ObterAsync(usuario, CancellationToken.None));
    }

    [Fact]
    public async Task EntradasDeUsuariosDiferentesNaoSeMisturam()
    {
        var sut = Novo(CacheEmMemoria());
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        await sut.GravarAsync(a, new List<VideoResponse> { Resposta("a.mp4") }, CancellationToken.None);

        Assert.Null(await sut.ObterAsync(b, CancellationToken.None));
        await sut.InvalidarAsync(b, CancellationToken.None);
        Assert.NotNull(await sut.ObterAsync(a, CancellationToken.None));
    }

    [Fact]
    public async Task Obter_ComDadoCorrompido_RetornaNullSemLancar()
    {
        var cache = CacheEmMemoria();
        var usuario = Guid.NewGuid();
        await cache.SetStringAsync($"videos:lista:{usuario:N}", "{isto nao e json");

        Assert.Null(await Novo(cache).ObterAsync(usuario, CancellationToken.None));
    }

    [Fact]
    public async Task RedisForaDoAr_LeituraRetornaNull()
    {
        Assert.Null(await Novo(new CacheComFalha()).ObterAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task RedisForaDoAr_GravarEInvalidarNaoLancam()
    {
        var sut = Novo(new CacheComFalha());

        await sut.GravarAsync(Guid.NewGuid(), new List<VideoResponse> { Resposta() }, CancellationToken.None);
        await sut.InvalidarAsync(Guid.NewGuid(), CancellationToken.None);
    }

    [Fact]
    public async Task NullVideoListCache_NuncaGuardaNada()
    {
        var sut = new NullVideoListCache();
        var usuario = Guid.NewGuid();

        await sut.GravarAsync(usuario, new List<VideoResponse> { Resposta() }, CancellationToken.None);
        await sut.InvalidarAsync(usuario, CancellationToken.None);

        Assert.Null(await sut.ObterAsync(usuario, CancellationToken.None));
    }
}
