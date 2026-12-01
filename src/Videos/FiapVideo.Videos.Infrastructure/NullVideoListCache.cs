using FiapVideo.Videos.Application;

namespace FiapVideo.Videos.Infrastructure;

// Usado quando o Redis não está configurado: toda leitura vai ao banco.
public class NullVideoListCache : IVideoListCache
{
    public Task<IReadOnlyList<VideoResponse>?> ObterAsync(Guid usuarioId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<VideoResponse>?>(null);

    public Task GravarAsync(Guid usuarioId, IReadOnlyList<VideoResponse> lista, CancellationToken ct) =>
        Task.CompletedTask;

    public Task InvalidarAsync(Guid usuarioId, CancellationToken ct) =>
        Task.CompletedTask;
}
