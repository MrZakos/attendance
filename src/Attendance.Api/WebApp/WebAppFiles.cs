using Microsoft.AspNetCore.StaticFiles;

namespace Attendance.Api.WebApp;

public static class WebAppFiles
{
    public const string AssetsPath = "/assets";
    public const string ImmutableAsset = "public, max-age=31536000, immutable";

    private static readonly string[] PageExtensions = [".html", ".htm"];

    public static FileExtensionContentTypeProvider StaticContentTypes { get; } = WithoutPages();

    public static IServiceCollection AddWebApp(this IServiceCollection services)
    {
        services.Configure<RouteOptions>(options => options.SetParameterPolicy<ClientRoute>(ClientRoute.Name));
        services.AddSingleton<WebAppShell>();
        return services;
    }

    public static IApplicationBuilder UseWebAppFiles(this IApplicationBuilder app)
    {
        app.UseStaticFiles(new StaticFileOptions
        {
            ContentTypeProvider = StaticContentTypes,
            OnPrepareResponse = file => file.Context.Response.Headers.CacheControl = IsAsset(file.Context.Request) ? ImmutableAsset : "no-cache",
        });
        app.MapWhen(context => IsAsset(context.Request), assets => assets.Run(context =>
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }));
        return app;
    }

    public static IEndpointRouteBuilder MapWebApp(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        string[] methods = [HttpMethods.Get, HttpMethods.Head];
        app.MapMethods($"/{{**path:nonfile:{ClientRoute.Name}}}", methods, Serve).WithOrder(int.MaxValue).AllowAnonymous().ExcludeFromDescription();
        app.MapMethods($"/{WebAppShell.IndexFile}", methods, Serve).AllowAnonymous().ExcludeFromDescription();
        return app;
    }

    private static bool IsAsset(HttpRequest request) => request.Path.StartsWithSegments(AssetsPath, StringComparison.OrdinalIgnoreCase);

    private static FileExtensionContentTypeProvider WithoutPages()
    {
        var provider = new FileExtensionContentTypeProvider();
        foreach (var extension in PageExtensions)
        {
            provider.Mappings.Remove(extension);
        }

        return provider;
    }

    private static Task<IResult> Serve(HttpContext context, WebAppShell shell) => shell.ServeAsync(context);
}
