using MyMediaVerse.Infrastructure.Clients.AI;
using MyMediaVerse.Infrastructure.Clients.Google;
using MyMediaVerse.Infrastructure.Clients.Itunes;
using MyMediaVerse.Infrastructure.Clients.Obsidian;
using MyMediaVerse.Infrastructure.Clients.OpenLibrary;
using MyMediaVerse.Infrastructure.Clients.PodcastIndex;
using MyMediaVerse.Infrastructure.Clients.Paperless;
using MyMediaVerse.Infrastructure.Clients.Readwise;
using MyMediaVerse.Infrastructure.Clients.TMDB;
using MyMediaVerse.Infrastructure.Clients.Trakt;
using MyMediaVerse.Infrastructure.Clients.Wayback;
using MyMediaVerse.Infrastructure.Clients.YouTube;
using MyMediaVerse.Infrastructure.Services.Podcasts;
using MyMediaVerse.Infrastructure.Services.Web;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MyMediaVerse.Application.Services;
using MyMediaVerse.Shared.Configuration;
using MyMediaVerse.Shared.Interfaces;
using Polly;

namespace MyMediaVerse.Web.API.Extensions;

public static class ExternalApiClientsExtensions
{
    public static IServiceCollection AddExternalApiClients(
        this IServiceCollection services,
        IConfiguration configuration,
        ILogger logger)
    {
        services.AddHttpClient();

        services.AddYouTubeApiClient(configuration);
        services.AddPodcastDirectories(configuration, logger);
        services.AddPodcastFeedReader(configuration);
        services.AddReadwiseClients(configuration, logger);
        services.AddOpenLibraryApiClient();
        services.AddPaperlessApiClient(configuration, logger);
        services.AddGoogleBooksApiClient();
        services.AddQuartzApiClient();
        services.AddGradientAIClient(configuration, logger);
        services.AddWebsiteScrapingClients(configuration);
        services.AddRssFeedClient();
        services.AddTmdbClient(configuration, logger);
        services.AddTraktClient();

        return services;
    }

    private static void AddYouTubeApiClient(this IServiceCollection services, IConfiguration configuration)
    {
        // "Import latest uploads" reads its default count from "YouTubeSync" (code defaults).
        services.Configure<YouTubeSyncOptions>(configuration.GetSection(YouTubeSyncOptions.SectionName));

        // The connected account (OAuth) lives in one scoped service, so the client and the
        // controller share its cached token within a request.
        services.AddHttpClient<YouTubeAuthService>();
        services.AddScoped<IYouTubeAuthService>(sp => sp.GetRequiredService<YouTubeAuthService>());
        services.AddScoped<IYouTubeAccessTokenProvider>(sp => sp.GetRequiredService<IYouTubeAuthService>());

        services.AddHttpClient<IYouTubeApiClient, YouTubeApiClient>(client =>
        {
            client.BaseAddress = new Uri("https://www.googleapis.com/youtube/v3/");
            client.DefaultRequestHeaders.Add("User-Agent", "MyMediaVerse/1.0");
        })
        // Retry transient rate limiting (429) and 5xx with exponential backoff + Retry-After.
        // Daily-quota 403s are handled in YouTubeApiClient (they must not be retried).
        .AddResilienceHandler("youtube-retry", builder =>
        {
            builder.AddRetry(YouTubeResilience.CreateRetryOptions());
        });
    }

    private static void AddPodcastDirectories(this IServiceCollection services, IConfiguration configuration, ILogger logger)
    {
        services.Configure<PodcastDirectoryOptions>(configuration.GetSection(PodcastDirectoryOptions.SectionName));

        // Apple's iTunes Search and Lookup APIs are free and keyless but rate limited, so every Apple call
        // (directory requests and enrichment alike) takes a slot from one process-wide token bucket.
        services.AddSingleton<ItunesRateLimiter>();
        services.AddTransient<ItunesRateLimitHandler>();
        services.AddHttpClient<IItunesLookupClient, ItunesLookupClient>(client =>
        {
            client.BaseAddress = new Uri("https://itunes.apple.com/");
            client.DefaultRequestHeaders.Add("User-Agent", "MyMediaVerse/1.0");
            client.Timeout = TimeSpan.FromSeconds(30);
        })
        .AddHttpMessageHandler<ItunesRateLimitHandler>();

        // Podcast Index is free with a key and secret; without them Apple is the only directory.
        var credentials = new PodcastIndexCredentials(
            configuration.GetEnvOrConfig("ApiKeys:PodcastIndexKey", "PODCASTINDEX_API_KEY"),
            configuration.GetEnvOrConfig("ApiKeys:PodcastIndexSecret", "PODCASTINDEX_API_SECRET"));
        if (!credentials.IsConfigured)
        {
            logger.LogWarning("Podcast Index is not configured; Apple Podcasts is the only podcast directory. Set PODCASTINDEX_API_KEY and PODCASTINDEX_API_SECRET to enable it.");
        }

        services.AddSingleton(credentials);
        services.AddTransient<PodcastIndexAuthHandler>();
        services.AddHttpClient<IPodcastIndexClient, PodcastIndexClient>(client =>
        {
            client.BaseAddress = new Uri(PodcastIndexClient.BaseUrl);
            client.DefaultRequestHeaders.Add("User-Agent", "MyMediaVerse/1.0");
            client.Timeout = TimeSpan.FromSeconds(15);
        })
        .AddHttpMessageHandler<PodcastIndexAuthHandler>();

        // The application sees one directory: Apple first, Podcast Index as the fallback when configured.
        services.AddScoped<ApplePodcastDirectory>();
        services.AddScoped<PodcastIndexDirectory>();
        services.AddScoped<IPodcastDirectory>(provider => new CompositePodcastDirectory(
            provider.GetRequiredService<ApplePodcastDirectory>(),
            provider.GetRequiredService<PodcastIndexCredentials>().IsConfigured
                ? provider.GetRequiredService<PodcastIndexDirectory>()
                : null,
            provider.GetRequiredService<ILogger<CompositePodcastDirectory>>()));
    }

    private static void AddPodcastFeedReader(this IServiceCollection services, IConfiguration configuration)
    {
        // Episode sync and the feed-episodes browser read their limits from "PodcastSync" (code defaults).
        services.Configure<PodcastSyncOptions>(configuration.GetSection(PodcastSyncOptions.SectionName));
        // The Readwise highlights step reads its per-call time budget from "ReadwiseSync" (code default).
        services.Configure<ReadwiseSyncOptions>(configuration.GetSection(ReadwiseSyncOptions.SectionName));

        // Podcast feeds are fetched from arbitrary hosts; the reader enforces the size cap and
        // applies this timeout to the whole read, not just the headers.
        services.AddHttpClient<IPodcastFeedReader, RssPodcastFeedReader>(client =>
        {
            client.DefaultRequestHeaders.Add("User-Agent", "MyMediaVerse/1.0");
            client.Timeout = TimeSpan.FromSeconds(15);
        });
    }

    private static void AddReadwiseClients(this IServiceCollection services, IConfiguration configuration, ILogger logger)
    {
        var apiKey = configuration.GetEnvOrConfig("ApiKeys:Readwise", "READWISE_API_KEY", "READWISE_API_TOKEN");
        var hasApiKey = !string.IsNullOrEmpty(apiKey) && apiKey != "READWISE_API_TOKEN";

        if (!hasApiKey)
        {
            logger.LogWarning("No valid Readwise API key found. Readwise + Reader functionality will be limited. Set READWISE_API_KEY env var, READWISE_API_TOKEN env var, or ApiKeys:Readwise in configuration.");
        }
        else
        {
            logger.LogInformation("Readwise API key configured successfully.");
        }

        services.AddHttpClient<IReadwiseApiClient, ReadwiseApiClient>(client =>
        {
            client.BaseAddress = new Uri("https://readwise.io/api/v2/");
            client.DefaultRequestHeaders.Add("User-Agent", "MyMediaVerse/1.0");
        });

        services.AddHttpClient<IReaderApiClient, ReaderApiClient>(client =>
        {
            client.BaseAddress = new Uri("https://readwise.io/api/v3/");
            client.DefaultRequestHeaders.Add("User-Agent", "MyMediaVerse/1.0");
        });
    }

    private static void AddOpenLibraryApiClient(this IServiceCollection services)
    {
        services.AddHttpClient<IOpenLibraryApiClient, OpenLibraryApiClient>(client =>
        {
            client.BaseAddress = new Uri("https://openlibrary.org/");
            client.DefaultRequestHeaders.Add("User-Agent", "MyMediaVerse/1.0 (https://github.com/yourrepo/projectloopbreaker)");
        });
    }

    private static void AddPaperlessApiClient(this IServiceCollection services, IConfiguration configuration, ILogger logger)
    {
        var apiUrl = configuration.GetEnvOrConfig("Paperless:ApiUrl", "PAPERLESS_API_URL");
        var apiToken = configuration.GetEnvOrConfig("Paperless:ApiToken", "PAPERLESS_API_TOKEN");
        var isConfigured = !string.IsNullOrEmpty(apiUrl) && !string.IsNullOrEmpty(apiToken);

        if (!isConfigured)
        {
            logger.LogWarning("Paperless-ngx API is not configured. Document sync unavailable. ApiUrl={ApiUrl}, ApiToken={TokenStatus}. Expected env vars: PAPERLESS_API_URL, PAPERLESS_API_TOKEN.",
                string.IsNullOrEmpty(apiUrl) ? "NOT CONFIGURED" : apiUrl,
                string.IsNullOrEmpty(apiToken) ? "NOT CONFIGURED" : "SET");
        }
        else
        {
            if (!apiUrl!.EndsWith('/'))
                apiUrl += "/";
            logger.LogInformation("Paperless-ngx API client configured. ApiUrl={ApiUrl}", apiUrl);
        }

        services.AddHttpClient<IPaperlessApiClient, PaperlessApiClient>(client =>
        {
            // When unconfigured, BaseAddress stays null — HttpClient throws
            // InvalidOperationException on first call, which surfaces as a clear error
            // rather than a silent request to a placeholder URL.
            if (isConfigured)
            {
                client.BaseAddress = new Uri(apiUrl!);
                client.DefaultRequestHeaders.Add("Authorization", $"Token {apiToken}");
            }

            client.DefaultRequestHeaders.Add("User-Agent", "MyMediaVerse/1.0");
            client.Timeout = TimeSpan.FromSeconds(60);
        });
    }

    private static void AddGoogleBooksApiClient(this IServiceCollection services)
    {
        services.AddHttpClient<IGoogleBooksApiClient, GoogleBooksApiClient>(client =>
        {
            client.BaseAddress = new Uri("https://www.googleapis.com/books/v1/");
            client.DefaultRequestHeaders.Add("User-Agent", "MyMediaVerse/1.0");
        })
        // Retry transient rate limiting (429) and 5xx with exponential backoff + Retry-After.
        // Daily-quota 403s are not retried.
        .AddResilienceHandler("googlebooks-retry", builder =>
        {
            builder.AddRetry(GoogleBooksResilience.CreateRetryOptions());
        });
    }

    private static void AddQuartzApiClient(this IServiceCollection services)
    {
        services.AddHttpClient<IQuartzApiClient, QuartzApiClient>(client =>
        {
            client.DefaultRequestHeaders.Add("User-Agent", "MyMediaVerse/1.0");
            client.Timeout = TimeSpan.FromSeconds(60);
        });
    }

    private static void AddGradientAIClient(this IServiceCollection services, IConfiguration configuration, ILogger logger)
    {
        var baseUrl = configuration.GetEnvOrConfigOrDefault("GradientAI:BaseUrl", "https://api.gradient.ai/api/v1/", "GRADIENT_BASE_URL");
        var gradientApiKey = configuration.GetEnvOrConfig("GradientAI:ApiKey", "GRADIENT_API_KEY");

        if (!string.IsNullOrEmpty(gradientApiKey))
        {
            logger.LogInformation("Gradient AI client configured for text generation.");
        }
        else
        {
            logger.LogWarning("Gradient AI API key not configured. Text generation will be disabled.");
        }

        services.AddHttpClient<IGradientAIClient, GradientAIClient>(client =>
        {
            client.BaseAddress = new Uri(baseUrl);
            client.DefaultRequestHeaders.Add("User-Agent", "MyMediaVerse/1.0");
            client.Timeout = TimeSpan.FromSeconds(60);

            if (!string.IsNullOrEmpty(gradientApiKey))
            {
                client.DefaultRequestHeaders.Add("Authorization", $"Bearer {gradientApiKey}");
            }
        });
    }

    private static void AddWebsiteScrapingClients(this IServiceCollection services, IConfiguration configuration)
    {
        // A dead host costs the whole timeout, and bulk enrichment meets many of them, so the
        // scraper gives up sooner than the other clients; a live page answers well within this.
        services.AddHttpClient<IWebsiteScraperService, WebsiteScraperService>(client =>
        {
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
            client.Timeout = TimeSpan.FromSeconds(15);
        });

        // Screenshot pipeline: options carry code defaults, so the section may be absent entirely.
        // The renderer is chosen by WebsiteScreenshots:Provider ("thumio" default, "none" to disable).
        services.Configure<WebsiteScreenshotOptions>(configuration.GetSection(WebsiteScreenshotOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System); // clock for thum.io request signing

        services.AddHttpClient<ThumIoScreenshotRenderer>(client =>
        {
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        services.AddScoped<IScreenshotRenderer>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<WebsiteScreenshotOptions>>().Value;
            return string.Equals(options.Provider, WebsiteScreenshotOptions.NoneProvider, StringComparison.OrdinalIgnoreCase)
                ? new NullScreenshotRenderer()
                : provider.GetRequiredService<ThumIoScreenshotRenderer>();
        });

        services.AddScoped<IScreenshotQuota, SyncStateScreenshotQuota>();
        services.AddScoped<IWebsiteScreenshotService, WebsiteScreenshotService>();

        // Enrichment helpers: both are keyless public services.
        services.Configure<WebsiteEnrichmentOptions>(configuration.GetSection(WebsiteEnrichmentOptions.SectionName));

        // The availability endpoint lives on archive.org (the snapshot links it returns point at
        // web.archive.org). Its timeout is the option the enrichment run also reads.
        services.AddHttpClient<IWaybackMachineClient, WaybackMachineClient>((provider, client) =>
        {
            var enrichment = provider.GetRequiredService<IOptions<WebsiteEnrichmentOptions>>().Value;
            client.BaseAddress = new Uri("https://archive.org/");
            client.DefaultRequestHeaders.Add("User-Agent", "MyMediaVerse/1.0");
            client.Timeout = TimeSpan.FromSeconds(Math.Max(1, enrichment.WaybackTimeoutSeconds));
        });

        // The link checker follows redirects itself so it can report the final status.
        services.AddHttpClient<ILinkChecker, HttpLinkChecker>(client =>
        {
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
            client.Timeout = TimeSpan.FromSeconds(10);
        })
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
    }

    private static void AddRssFeedClient(this IServiceCollection services)
    {
        services.AddHttpClient<IRssFeedService, RssFeedService>(client =>
        {
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
            client.Timeout = TimeSpan.FromSeconds(15);
        });
    }

    private static void AddTmdbClient(this IServiceCollection services, IConfiguration configuration, ILogger logger)
    {
        var apiKey = configuration.GetEnvOrConfig("ApiKeys:TMDB", "TMDB_API_KEY");
        var hasApiKey = !string.IsNullOrEmpty(apiKey) && apiKey != "TMDB_API_KEY";

        if (!hasApiKey)
        {
            logger.LogWarning("No valid TMDB API key found. TMDB functionality will be limited. Set TMDB_API_KEY env var or ApiKeys:TMDB in configuration.");
        }

        services.AddHttpClient<ITmdbApiClient, TmdbApiClient>(client =>
        {
            client.BaseAddress = new Uri("https://api.themoviedb.org/3/");
            client.DefaultRequestHeaders.Add("User-Agent", "MyMediaVerse/1.0 (https://github.com/rnacodes/my-mediaverse)");
        })
        // Back off when TMDB asks: retry 429 and 5xx with exponential backoff + Retry-After.
        .AddResilienceHandler("tmdb-retry", builder =>
        {
            builder.AddRetry(TmdbResilience.CreateRetryOptions());
        });
    }

    private static void AddTraktClient(this IServiceCollection services)
    {
        services.AddHttpClient<ITraktApiClient, TraktApiClient>(client =>
        {
            client.BaseAddress = new Uri("https://api.trakt.tv/");
            client.DefaultRequestHeaders.Add("trakt-api-version", "2");
            client.DefaultRequestHeaders.Add("User-Agent", "MyMediaVerse/1.0");
        });
    }
}
