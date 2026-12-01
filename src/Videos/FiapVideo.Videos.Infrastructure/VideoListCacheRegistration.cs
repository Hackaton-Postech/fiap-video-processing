using System.Diagnostics.CodeAnalysis;
using FiapVideo.Videos.Application;
using Microsoft.Extensions.DependencyInjection;

namespace FiapVideo.Videos.Infrastructure;

[ExcludeFromCodeCoverage(Justification = "Raiz de composicao: apenas registra servicos")]
public static class VideoListCacheRegistration
{
    public static IServiceCollection AddVideoListCache(this IServiceCollection services, string? redisConnectionString)
    {
        if (string.IsNullOrWhiteSpace(redisConnectionString))
        {
            services.AddSingleton<IVideoListCache, NullVideoListCache>();
            return services;
        }

        services.AddStackExchangeRedisCache(o =>
        {
            o.Configuration = redisConnectionString;
            o.InstanceName = "fiapvideo:";
        });
        services.AddSingleton<IVideoListCache, RedisVideoListCache>();
        return services;
    }
}
