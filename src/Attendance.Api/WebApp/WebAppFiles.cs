namespace Attendance.Api.WebApp;

public static class WebAppFiles
{
    public const string AssetsPath = "/assets";
    public const string ImmutableAsset = "public, max-age=31536000, immutable";

    public static IServiceCollection AddWebApp(this IServiceCollection services)
    {
        services.Configure<RouteOptions>(options => options.SetParameterPolicy<ClientRoute>(ClientRoute.Name));
        services.AddSingleton<WebAppShell>();
        return services;
    }

    public static IApplicationBuilder UseWebAppFiles(this IApplicationBuilder app) =>
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = file => file.Context.Response.Headers.CacheControl =
                file.Context.Request.Path.StartsWithSegments(AssetsPath, StringComparison.OrdinalIgnoreCase) ? ImmutableAsset : "no-cache",
        });

    public static IEndpointRouteBuilder MapWebApp(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        string[] methods = [HttpMethods.Get, HttpMethods.Head];
        app.MapMethods($"/{{**path:nonfile:{ClientRoute.Name}}}", methods, Serve).WithOrder(int.MaxValue).AllowAnonymous().ExcludeFromDescription();
        app.MapMethods($"/{WebAppShell.IndexFile}", methods, Serve).AllowAnonymous().ExcludeFromDescription();
        return app;
    }

    private static Task<IResult> Serve(HttpContext context, WebAppShell shell) => shell.ServeAsync(context);
}
