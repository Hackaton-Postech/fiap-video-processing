using System.Text;
using FiapVideo.Videos.Application;
using FiapVideo.Videos.Domain;
using NSubstitute;

namespace FiapVideo.Videos.UnitTests;

public class VideoListCacheTests
{
    private readonly IVideoRepository _repo = Substitute.For<IVideoRepository>();
    private readonly IVideoStorage _storage = Substitute.For<IVideoStorage>();
    private readonly FakeVideoListCache _cache = new();
    private readonly VideoService _servico;
    private readonly StatusEventHandler _tratador;

    public VideoListCacheTests()
    {
        _servico = new VideoService(_repo, _storage, _cache);
        _tratador = new StatusEventHandler(_repo, _cache);
    }

    private void RepositorioRetorna(Guid usuarioId, params Video[] videos) =>
        _repo.ListarPorUsuarioAsync(usuarioId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Video>>(videos.ToList()));

    private static EnviarVideoCommand Comando(Guid usuarioId, string nome = "video.mp4") =>
        new(usuarioId, "pedro@teste.com", "Pedro", nome, "video/mp4", 3, new MemoryStream(new byte[] { 1, 2, 3 }));

    [Fact]
    public async Task Listar_PrimeiraChamada_BuscaNoRepositorioEGravaNoCache()
    {
        var usuario = Guid.NewGuid();
        RepositorioRetorna(usuario, Video.Criar(Guid.NewGuid(), usuario, "a.mp4", "k1", 10));

        var lista = await _servico.ListarAsync(usuario);

        Assert.Single(lista);
        Assert.True(_cache.Itens.ContainsKey(usuario));
        await _repo.Received(1).ListarPorUsuarioAsync(usuario, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Listar_SegundaChamada_UsaOCacheSemIrAoRepositorio()
    {
        var usuario = Guid.NewGuid();
        RepositorioRetorna(usuario, Video.Criar(Guid.NewGuid(), usuario, "a.mp4", "k1", 10));

        var primeira = await _servico.ListarAsync(usuario);
        var segunda = await _servico.ListarAsync(usuario);

        Assert.Equal(primeira.Select(v => v.Id), segunda.Select(v => v.Id));
        await _repo.Received(1).ListarPorUsuarioAsync(usuario, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Listar_ListaVazia_TambemFicaEmCache()
    {
        var usuario = Guid.NewGuid();
        RepositorioRetorna(usuario);

        await _servico.ListarAsync(usuario);
        await _servico.ListarAsync(usuario);

        await _repo.Received(1).ListarPorUsuarioAsync(usuario, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Enviar_Valido_InvalidaOCacheDoUsuario()
    {
        var usuario = Guid.NewGuid();

        await _servico.EnviarAsync(Comando(usuario));

        Assert.Contains(usuario, _cache.Invalidados);
    }

    [Fact]
    public async Task Enviar_Invalido_NaoInvalidaOCache()
    {
        var usuario = Guid.NewGuid();

        await Assert.ThrowsAsync<ValidacaoException>(() => _servico.EnviarAsync(Comando(usuario, "documento.txt")));

        Assert.Empty(_cache.Invalidados);
    }

    [Fact]
    public async Task Listar_DepoisDeEnviar_BuscaDeNovoNoRepositorio()
    {
        var usuario = Guid.NewGuid();
        RepositorioRetorna(usuario);

        await _servico.ListarAsync(usuario);
        await _servico.EnviarAsync(Comando(usuario));
        await _servico.ListarAsync(usuario);

        await _repo.Received(2).ListarPorUsuarioAsync(usuario, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EventoQueAltera_InvalidaOCacheDoDonoDoVideo()
    {
        var usuario = Guid.NewGuid();
        var video = Video.Criar(Guid.NewGuid(), usuario, "a.mp4", "k1", 10);
        _repo.MarcarProcessandoAsync(video.Id, Arg.Any<CancellationToken>()).Returns(true);
        _repo.ObterPorIdAsync(video.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Video?>(video));
        var corpo = Encoding.UTF8.GetBytes($$"""{"videoId":"{{video.Id}}"}""");

        var resultado = await _tratador.AplicarAsync("video.processando", corpo);

        Assert.Equal(ResultadoStatus.Alterado, resultado);
        Assert.Contains(usuario, _cache.Invalidados);
    }

    [Fact]
    public async Task EventoSemEfeito_NaoInvalidaOCache()
    {
        var id = Guid.NewGuid();
        _repo.MarcarProcessandoAsync(id, Arg.Any<CancellationToken>()).Returns(false);
        var corpo = Encoding.UTF8.GetBytes($$"""{"videoId":"{{id}}"}""");

        var resultado = await _tratador.AplicarAsync("video.processando", corpo);

        Assert.Equal(ResultadoStatus.SemEfeito, resultado);
        Assert.Empty(_cache.Invalidados);
        await _repo.DidNotReceive().ObterPorIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EventoQueAlteraComVideoNaoEncontrado_NaoQuebraENaoInvalida()
    {
        var id = Guid.NewGuid();
        _repo.MarcarProcessandoAsync(id, Arg.Any<CancellationToken>()).Returns(true);
        _repo.ObterPorIdAsync(id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Video?>(null));
        var corpo = Encoding.UTF8.GetBytes($$"""{"videoId":"{{id}}"}""");

        var resultado = await _tratador.AplicarAsync("video.processando", corpo);

        Assert.Equal(ResultadoStatus.Alterado, resultado);
        Assert.Empty(_cache.Invalidados);
    }
}
