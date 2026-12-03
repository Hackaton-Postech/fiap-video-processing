using Prometheus;

namespace FiapVideo.Videos.Infrastructure;

public static class Metricas
{
    public static readonly Counter EventosDeStatus = Metrics.CreateCounter(
        "fiapvideo_status_eventos_total", "Eventos de status consumidos pela Video API.", "evento", "resultado");

    public static readonly Counter CacheDaLista = Metrics.CreateCounter(
        "fiapvideo_cache_lista_total", "Consultas ao cache da listagem de vídeos.", "resultado");
}
