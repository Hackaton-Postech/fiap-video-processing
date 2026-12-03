using System.Diagnostics.CodeAnalysis;
using Prometheus;

namespace FiapVideo.Worker;

[ExcludeFromCodeCoverage(Justification = "Declaracao das metricas; exercitada pelos testes de ponta a ponta (scripts/smoke-*.sh)")]
public static class Metricas
{
    public static readonly Counter Videos = Metrics.CreateCounter(
        "fiapvideo_worker_videos_total", "Vídeos tratados pelo Worker.", "resultado");

    public static readonly Histogram Duracao = Metrics.CreateHistogram(
        "fiapvideo_worker_processamento_segundos", "Duração do processamento de um vídeo no Worker.",
        new HistogramConfiguration { Buckets = Histogram.ExponentialBuckets(0.5, 2, 10) });
}
