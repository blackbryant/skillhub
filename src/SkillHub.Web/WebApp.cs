using System.Diagnostics;
using System.Text.Encodings.Web;
using Serilog;
using Serilog.Events;
using SkillHub.Application;
using SkillHub.Application.Ports;
using SkillHub.Application.Web;
using SkillHub.Domain.Abstractions;
using SkillHub.Infrastructure;
using SkillHub.Infrastructure.Logging;
using SkillHub.Web.Endpoints;
using SkillHub.Web.Security;

namespace SkillHub.Web;

/// <summary>組合根：DI、Kestrel、middleware、端點。</summary>
internal static class WebApp
{
    public const long MaxRequestBodyBytes = 2 * 1024 * 1024;

    public static WebApplication Build(WebOptions options)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = [.. options.HostArgs],
            WebRootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot"),
        });

        // research R9：只聽 localhost、擋 DNS rebinding、不開 CORS
        builder.Configuration["AllowedHosts"] = "localhost;127.0.0.1;[::1]";
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.ListenLocalhost(options.Port);
            kestrel.AddServerHeader = false;
            kestrel.Limits.MaxRequestBodySize = MaxRequestBodyBytes;
        });

        // research R19：Serilog 寫 stderr；stdout 只有啟動訊息
        var logger = new LoggerConfiguration()
            .MinimumLevel.Is(options.Verbose ? LogEventLevel.Information : LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.Extensions.Hosting.Internal.Host", LogEventLevel.Fatal)
            .MinimumLevel.Override("Microsoft.AspNetCore.Server.Kestrel", LogEventLevel.Fatal)
            .WriteTo.Sink(new StderrSink(Console.Error))
            .CreateLogger();
        builder.Logging.ClearProviders();
        builder.Logging.AddSerilog(logger, dispose: true);

        builder.Services.ConfigureHttpJsonOptions(json =>
            json.SerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping);

        builder.Services.AddSingleton(sp =>
        {
            var configured = sp.GetRequiredService<IConfiguration>()[WebSettings.SkillsRootKey];
            return new WebSettings(Path.GetFullPath(string.IsNullOrWhiteSpace(configured) ? options.SkillsRoot : configured));
        });
        builder.Services.AddSingleton<ISkillFileSystem, PhysicalSkillFileSystem>();
        builder.Services.AddSingleton<ISkillLocator, FileSystemSkillLocator>();
        builder.Services.AddSingleton<ISkillDocumentReader, FileSkillDocumentReader>();
        builder.Services.AddSingleton<SkillValidator>();
        builder.Services.AddSingleton<BrowseCatalogUseCase>();
        builder.Services.AddSingleton<GetSkillDetailUseCase>();
        builder.Services.AddSingleton<ValidateContentUseCase>();

        var app = builder.Build();

        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseMiddleware<ApiExceptionMiddleware>();
        if (options.Verbose)
        {
            app.Use(async (context, next) =>
            {
                var stopwatch = Stopwatch.StartNew();
                await next(context).ConfigureAwait(false);
                // 只記錄方法、路徑、狀態與耗時，不記錄查詢字串與內容（research R19）
                app.Logger.LogInformation("{Method} {Path} → {Status}（{ElapsedMs} ms）",
                    context.Request.Method, context.Request.Path, context.Response.StatusCode, stopwatch.ElapsedMilliseconds);
            });
        }

        app.UseStaticFiles();

        app.MapHealth();
        app.MapCatalog();
        app.MapDocs();
        app.MapValidate();
        app.MapFallback("/api/{**rest}", () => ApiErrors.UnknownApi());
        app.MapFallbackToFile("index.html");
        return app;
    }
}
