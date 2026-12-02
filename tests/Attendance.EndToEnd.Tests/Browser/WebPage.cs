using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Attendance.EndToEnd.Tests.Browser;

public sealed class WebPage : IAsyncDisposable
{
    public const string Phone = "phone";
    public const string Desktop = "desktop";
    public const string BrowserTimeZone = "America/New_York";

    private const string RecordViolations = """
        window.cspViolations = [];
        document.addEventListener(
            "securitypolicyviolation",
            (event) => window.cspViolations.push(`${event.effectiveDirective} ${event.blockedURI} ${event.sourceFile}:${event.lineNumber}`),
            true);
        """;

    private static readonly Dictionary<string, ViewportSize> Viewports = new(StringComparer.Ordinal)
    {
        [Phone] = new ViewportSize { Width = 390, Height = 844 },
        [Desktop] = new ViewportSize { Width = 1280, Height = 800 },
    };

    private readonly IBrowserContext _context;
    private readonly List<string> _pageErrors = [];
    private readonly string _look;

    private WebPage(IBrowserContext context, IPage page, string look)
    {
        _context = context;
        _look = look;
        Page = page;
        Page.PageError += (_, error) => _pageErrors.Add(error);
    }

    public IPage Page { get; }

    public static async Task<WebPage> OpenAsync(BrowserFixture browser, Uri address, string locale, string device)
    {
        ArgumentNullException.ThrowIfNull(browser);
        ArgumentNullException.ThrowIfNull(address);

        var context = await browser.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = address.ToString(),
            Locale = locale,
            ViewportSize = Viewports[device],
            TimezoneId = BrowserTimeZone,
        });
        await context.AddInitScriptAsync(RecordViolations);
        return new WebPage(context, await context.NewPageAsync(), $"{locale}-{device}");
    }

    public ILocator Heading(string name) => Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = name, Exact = true });

    public ILocator Button(string name) => Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = name, Exact = true });

    public ILocator Field(string label) =>
        Page.GetByLabel(new Regex($@"^{Regex.Escape(label)}(\s*\*)?$", RegexOptions.None, TimeSpan.FromSeconds(1)));

    public async Task SignInAsync(string signInName, string password, string nameLabel, string passwordLabel, string submit)
    {
        await Field(nameLabel).FillAsync(signInName);
        await Field(passwordLabel).FillAsync(password);
        await Button(submit).ClickAsync();
    }

    public async Task ShouldBeCleanAsync()
    {
        (await Page.EvaluateAsync<string[]>("() => window.cspViolations")).ShouldBeEmpty();
        _pageErrors.ShouldBeEmpty();
    }

    public async Task ScreenshotAsync(string name)
    {
        var folder = RepositoryFiles.PathOf("artifacts", "screenshots");
        Directory.CreateDirectory(folder);
        await Page.ScreenshotAsync(new PageScreenshotOptions
        {
            Path = Path.Combine(folder, $"{name}-{_look}.png"),
            FullPage = true,
            Animations = ScreenshotAnimations.Disabled,
        });
    }

    public async ValueTask DisposeAsync() => await _context.DisposeAsync();
}
