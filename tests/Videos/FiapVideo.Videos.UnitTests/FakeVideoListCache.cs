using FiapVideo.Videos.Application;

namespace FiapVideo.Videos.UnitTests;

public class FakeVideoListCache : IVideoListCache
{
    public Dictionary<Guid, IReadOnlyList<VideoResponse>> Itens { get; } = new();
    public List<Guid> Invalidados { get; } = new();

    public Task<IReadOnlyList<VideoResponse>?> ObterAsync(Guid usuarioId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<VideoResponse>?>(Itens.TryGetValue(usuarioId, out var lista) ? lista : null);

    public Task GravarAsync(Guid usuarioId, IReadOnlyList<VideoResponse> lista, CancellationToken ct)
    {
        Itens[usuarioId] = lista;
        return Task.CompletedTask;
    }

    public Task InvalidarAsync(Guid usuarioId, CancellationToken ct)
    {
        Invalidados.Add(usuarioId);
        Itens.Remove(usuarioId);
        return Task.CompletedTask;
    }
}
