using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using fiskaltrust.Api.PosSystem.Core;
using fiskaltrust.Api.PosSystem.Core.InStoreApp;
using fiskaltrust.Api.PosSystem.Core.Interfaces;
using fiskaltrust.Api.PosSystem.Core.Models;
using fiskaltrust.Api.PosSystem.Local;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Common.Extensions;
using fiskaltrust.Launcher.Extensions;
using fiskaltrust.Launcher.Middleware.LocalPosSystemApi;
using fiskaltrust.storage.serialization.V0;

using Microsoft.Extensions.Options;

namespace fiskaltrust.Launcher.Middleware;

/// <summary>
/// Serves the local PosSystem API on top of the queue. It is a plain hosted service that is registered after the
/// <see cref="MiddlewareProvider"/>, so the host guarantees the queue is started before <see cref="StartAsync"/> is called.
/// If the API cannot be started the host does not complete its start and stops the launcher.
/// </summary>
public class PosSystemApiProvider : IHostedService
{
    private readonly LauncherConfiguration _launcherConfiguration;
    private readonly ftCashBoxConfiguration _cashBoxConfiguration;
    private readonly PackageServiceProviderFactory _packages;
    private readonly ILogger _logger;
    private readonly ILoggerFactory _loggerFactory;

    private readonly IMiddlewareClientProvider _middlewareClientProvider;

    private WebApplication? _app;

    public PosSystemApiProvider(ftCashBoxConfiguration cashBoxConfiguration, PackageServiceProviderFactory packages, IMiddlewareClientProvider middlewareClientProvider)
    {
        _loggerFactory = PackageLogging.CreateFactory(MiddlewarePackages.PosSystemApi);
        _logger = _loggerFactory.CreateLogger<PosSystemApiProvider>();
        _cashBoxConfiguration = cashBoxConfiguration;
        _packages = packages;

        _middlewareClientProvider = middlewareClientProvider;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var helper = GetHelper(_cashBoxConfiguration);

        var builder = WebApplication.CreateBuilder();

        // The settings are resolved from the configuration of the helper, which is the same the helper itself would get.
        builder.Configuration.AddInMemoryCollection(_packages.ProcessConfiguration(helper)
            .Select(entry => new KeyValuePair<string, string?>(entry.Key, entry.Value?.ToString())));
        builder.Services.AddLocalPosSystemApiOptions(helper.Id);

        builder.Services.AddHttpContextAccessor();
        builder.Services.AddProblemDetails();
        builder.Services.AddHttpClient();
        builder.Services.Configure<Microsoft.Extensions.Hosting.HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(45));
        builder.Services.AddEndpointsApiExplorer();

        builder.Services.AddHttpClient<CloudClient>().AddTypedClient((httpClient, sp) => new CloudClient(httpClient, sp.GetRequiredService<IOptions<PosSystemApiCoreLocalOptions>>().Value.PosSystemApiCloudUri.ToString()));
        builder.Services.AddSingleton(_loggerFactory);
        builder.Services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));

        builder.Services.AddCors(options => options.AddPolicy("AllowSpecificOrigin", policy => policy
            .AllowAnyOrigin()
            .AllowAnyHeader()
            .AllowAnyMethod()));

        // The core and what it needs from the host.
        builder.Services.AddPosSystemApiCoreForLocal();
        builder.Services.AddSingleton<IMiddlewareConfigurationService, LocalMiddlewareConfigurationService>();
        builder.Services.AddSingleton(_middlewareClientProvider.Client);
        builder.Services.AddScoped<IInStoreAppService, InStoreAppService>();
        builder.Services.AddSingleton<IStorageFactory>(sp =>
        {
            var databasePath = sp.GetRequiredService<IOptions<PosSystemApiCoreLocalOptions>>().Value.DatabasePath;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(databasePath)!);
            return new StorageFactory(_loggerFactory, databasePath);
        });

        _app = builder.Build();

        var helperUri = new Uri(_app.Services.GetRequiredService<IOptions<PosSystemApiCoreLocalOptions>>().Value.LocalPosSystemApiHelperUrl);
        _app.Urls.Add($"{helperUri.Scheme}://{helperUri.Host}:{helperUri.Port}");
        _app.UseCors("AllowSpecificOrigin");

        if (builder.Environment.IsDevelopment())
        {
            _app.UseDeveloperExceptionPage();
        }
        else
        {
            _app.UseExceptionHandler();
        }

        if (!string.IsNullOrWhiteSpace(helperUri.AbsolutePath) && helperUri.AbsolutePath != "/")
        {
            _app.UsePathBase(helperUri.AbsolutePath);
        }

        _app.MapGet("/version", () => JsonSerializer.Serialize(new[]
        {
            Assembly.GetExecutingAssembly().GetName().Name!,
            Common.Constants.Version.CurrentVersion?.ToString() ?? FileVersionInfo.GetVersionInfo(Assembly.GetExecutingAssembly().Location).ProductVersion!,
            "[api:v0, api:v2]"
        }));

        _app.MapGroup("/")
            .MapEcho()
            .MapSign()
            .MapJournal()
            .MapPay();

        // Everything else is served by the cloud.
        _app.MapGroup("v2/issue").Map("{**path}", Forward);
        _app.MapGroup("v2/cart").Map("{**path}", Forward);
        _app.MapGroup("v2/order").Map("{**path}", Forward);

        foreach (var name in new[] { "issue", "cart", "order" })
        {
            _app.Map($"v2/{name}Request", Forward);
            _app.Map($"v2/{name}Response", Forward);
            _app.Map($"v2/Peek{name}RequestState", Forward);
        }

        try
        {
            await _app.StartAsync(cancellationToken);

            _logger.LogInformation("The local PosSystem API is running on {Url}.", helperUri);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(e, "Could not start the local PosSystem API.");
            throw;
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_app is not null)
        {
            await _app.StopAsync(cancellationToken);
            await _app.DisposeAsync();
            _app = null;
        }
    }

    private static PackageConfiguration GetHelper(ftCashBoxConfiguration cashBoxConfiguration)
    {
        var helpers = cashBoxConfiguration.helpers?.Where(h => h.Package == MiddlewarePackages.LocalPosSystemApiHelper).ToList() ?? [];
        return helpers.Count switch
        {
            1 => helpers[0],
            0 => throw new InvalidOperationException($"The cashbox contains no {MiddlewarePackages.LocalPosSystemApiHelper} helper, which defines where the PosSystem API is served. Add it to the cashbox."),
            _ => throw new InvalidOperationException($"Multiple {MiddlewarePackages.LocalPosSystemApiHelper} helpers found in the cashbox. Only one helper per cashbox is allowed."),
        };
    }

    private static Task<IResult> Forward(HttpContext context, CloudClient cloudClient) => cloudClient.ForwardAsync(context);
}
