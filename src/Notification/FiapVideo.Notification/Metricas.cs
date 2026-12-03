using System.Diagnostics.CodeAnalysis;
using Prometheus;

namespace FiapVideo.Notification;

[ExcludeFromCodeCoverage(Justification = "Declaracao das metricas; exercitada pelo teste de ponta a ponta (scripts/smoke-notification.sh)")]
public static class Metricas
{
    public static readonly Counter Emails = Metrics.CreateCounter(
        "fiapvideo_notification_emails_total", "Notificações de falha por e-mail.", "resultado");
}
