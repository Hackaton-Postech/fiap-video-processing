using System.Text;
using System.Text.Json;
using FiapVideo.Videos.Application;
using NSubstitute;

namespace FiapVideo.Videos.UnitTests;

public class StatusEventHandlerTests
{
    private readonly IVideoRepository _repo = Substitute.For<IVideoRepository>();
    private readonly FakeVideoListCache _cache = new();
    private readonly StatusEventHandler _sut;

    public StatusEventHandlerTests()
    {
        _sut = new StatusEventHandler(_repo, _cache);
    }

    private static byte[] Corpo(string json) => Encoding.UTF8.GetBytes(json);

    // Formatos exatos publicados pelo Worker (camelCase): se o contrato mudar, estes testes quebram.
    private static string Processando(Guid id) =>
        $$"""{"videoId":"{{id}}","emUtc":"2026-11-28T10:00:00Z"}""";

    private static string Processado(Guid id, string chaveZip = "u/v/frames.zip") =>
        $$"""{"videoId":"{{id}}","usuarioId":"{{Guid.NewGuid()}}","email":"a@b.com","nome":"Pedro","nomeOriginal":"v.mp4","chaveZip":"{{chaveZip}}","totalFrames":6,"emUtc":"2026-11-28T10:00:00Z"}""";

    private static string Falhou(Guid id, string mensagem = "arquivo corrompido") =>
        $$"""{"videoId":"{{id}}","usuarioId":"{{Guid.NewGuid()}}","email":"a@b.com","nome":"Pedro","nomeOriginal":"v.mp4","mensagem":"{{mensagem}}","emUtc":"2026-11-28T10:00:00Z"}""";

    [Fact]
    public async Task Processando_QuandoOVideoMuda_RetornaAlterado()
    {
        var id = Guid.NewGuid();
        _repo.MarcarProcessandoAsync(id, Arg.Any<CancellationToken>()).Returns(true);

        var resultado = await _sut.AplicarAsync("video.processando", Corpo(Processando(id)));

        Assert.Equal(ResultadoStatus.Alterado, resultado);
    }

    [Fact]
    public async Task Processando_EventoRepetido_RetornaSemEfeito()
    {
        var id = Guid.NewGuid();
        _repo.MarcarProcessandoAsync(id, Arg.Any<CancellationToken>()).Returns(false);

        var resultado = await _sut.AplicarAsync("video.processando", Corpo(Processando(id)));

        Assert.Equal(ResultadoStatus.SemEfeito, resultado);
    }

    [Fact]
    public async Task Processado_PassaOIdEAChaveDoZipParaORepositorio()
    {
        var id = Guid.NewGuid();
        _repo.MarcarConcluidoAsync(id, "u/v/frames.zip", Arg.Any<CancellationToken>()).Returns(true);

        var resultado = await _sut.AplicarAsync("video.processado", Corpo(Processado(id)));

        Assert.Equal(ResultadoStatus.Alterado, resultado);
        await _repo.Received(1).MarcarConcluidoAsync(id, "u/v/frames.zip", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Falhou_PassaOIdEAMensagemParaORepositorio()
    {
        var id = Guid.NewGuid();
        _repo.MarcarFalhaAsync(id, "arquivo corrompido", Arg.Any<CancellationToken>()).Returns(true);

        var resultado = await _sut.AplicarAsync("video.falhou", Corpo(Falhou(id)));

        Assert.Equal(ResultadoStatus.Alterado, resultado);
        await _repo.Received(1).MarcarFalhaAsync(id, "arquivo corrompido", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CamposDesconhecidosNoJson_SaoIgnorados()
    {
        var id = Guid.NewGuid();
        _repo.MarcarProcessandoAsync(id, Arg.Any<CancellationToken>()).Returns(true);
        var json = $$"""{"videoId":"{{id}}","campoNovo":123}""";

        var resultado = await _sut.AplicarAsync("video.processando", Corpo(json));

        Assert.Equal(ResultadoStatus.Alterado, resultado);
    }

    [Fact]
    public async Task RoutingKeyDesconhecida_RetornaEventoDesconhecidoSemTocarNoRepositorio()
    {
        var resultado = await _sut.AplicarAsync("video.enviado", Corpo("{}"));

        Assert.Equal(ResultadoStatus.EventoDesconhecido, resultado);
        Assert.Empty(_repo.ReceivedCalls());
    }

    [Fact]
    public async Task CorpoIlegivel_LancaJsonException()
    {
        await Assert.ThrowsAnyAsync<JsonException>(
            () => _sut.AplicarAsync("video.processado", Corpo("{isto nao e json")));

        Assert.Empty(_repo.ReceivedCalls());
    }

    [Fact]
    public async Task CorpoNulo_LancaEventoInvalido()
    {
        await Assert.ThrowsAsync<EventoInvalidoException>(
            () => _sut.AplicarAsync("video.processando", Corpo("null")));
    }

    [Theory]
    [InlineData("video.processando")]
    [InlineData("video.processado")]
    [InlineData("video.falhou")]
    public async Task VideoIdAusente_LancaEventoInvalidoSemTocarNoRepositorio(string routingKey)
    {
        var json = """{"chaveZip":"u/v/frames.zip","mensagem":"erro"}""";

        await Assert.ThrowsAsync<EventoInvalidoException>(
            () => _sut.AplicarAsync(routingKey, Corpo(json)));

        Assert.Empty(_repo.ReceivedCalls());
    }

    [Fact]
    public async Task Processado_SemChaveDoZip_LancaEventoInvalido()
    {
        await Assert.ThrowsAsync<EventoInvalidoException>(
            () => _sut.AplicarAsync("video.processado", Corpo(Processado(Guid.NewGuid(), chaveZip: ""))));

        Assert.Empty(_repo.ReceivedCalls());
    }
}
