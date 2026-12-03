using Prometheus;

namespace FiapVideo.Videos.Api;

public static class MetricasApi
{
    public static readonly Counter VideosEnviados = Metrics.CreateCounter(
        "fiapvideo_videos_enviados_total", "Vídeos aceitos no upload.");
}
