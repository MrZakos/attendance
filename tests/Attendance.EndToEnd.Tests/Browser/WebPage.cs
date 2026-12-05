using System.Text.RegularExpressions;
using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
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

    private const string RecordBodies = """
        (() => {
            const send = window.fetch.bind(window);
            window.sentBodies = [];
            window.fetch = async (input, init) => {
                const request = input instanceof Request && init === undefined ? input : new Request(input, init);
                const path = new URL(request.url).pathname;
                if (path.startsWith("/api/")) {
                    window.sentBodies.push({ method: request.method, path, body: await request.clone().text() });
                }

                return send(request);
            };
        })();
        """;

    private const string AnimationsFinished = """
        async () => {
            const deadline = performance.now() + 5000;
            const twoFrames = () => new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(resolve)));
            while (performance.now() < deadline) {
                await twoFrames();
                const running = document.getAnimations()
                    .filter((animation) => animation.playState === "running" && animation.effect?.getComputedTiming().endTime !== Infinity);
                if (running.length === 0) {
                    return;
                }

                await Promise.race([
                    Promise.all(running.map((animation) => animation.finished.catch(() => undefined))),
                    new Promise((resolve) => setTimeout(resolve, Math.max(0, deadline - performance.now()))),
                ]);
            }
        }
        """;

    private static readonly string[] AccessibilityRules = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"];

    private static readonly Dictionary<string, ViewportSize> Viewports = new(StringComparer.Ordinal)
    {
        [Phone] = new ViewportSize { Width = 390, Height = 844 },
        [Desktop] = new ViewportSize { Width = 1280, Height = 800 },
    };

    private readonly IBrowserContext _context;
    private readonly List<string> _pageErrors = [];
    private readonly List<string> _accessibilityFindings = [];
    private readonly string _look;

    private WebPage(IBrowserContext context, IPage page, string look)
    {
        _context = context;
        _look = look;
        Page = page;
        Page.PageError += (_, error) => _pageErrors.Add(error);
    }

    public IPage Page { get; }

    public static Task<WebPage> OpenAsync(BrowserFixture browser, Uri address, string locale, string device) =>
        OpenAsync(browser, address, locale, device, BrowserTimeZone);

    public static async Task<WebPage> OpenAsync(BrowserFixture browser, Uri address, string locale, string device, string timeZone)
    {
        ArgumentNullException.ThrowIfNull(browser);
        ArgumentNullException.ThrowIfNull(address);

        var context = await browser.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = address.ToString(),
            Locale = locale,
            ViewportSize = Viewports[device],
            TimezoneId = timeZone,
        });
        await context.AddInitScriptAsync(RecordViolations);
        await context.AddInitScriptAsync(RecordBodies);
        return new WebPage(context, await context.NewPageAsync(), $"{locale}-{device}");
    }

    public async Task<IReadOnlyList<string>> BodiesSentAsync(string method, string path) =>
        await Page.EvaluateAsync<string[]>(
            "([method, path]) => window.sentBodies.filter((sent) => sent.method === method && sent.path === path).map((sent) => sent.body)",
            new[] { method, path });

    public ILocator Heading(string name) => Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = name, Exact = true });

    public ILocator Button(string name) => Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = name, Exact = true });

    public static IReadOnlyList<(string Language, string Device)> Looks { get; } =
        [("de-CH", Phone), ("de-CH", Desktop), ("en", Phone), ("en", Desktop)];

    public static Regex Label(string label) =>
        new($@"^{Regex.Escape(label)}(\s*\*)?$", RegexOptions.None, TimeSpan.FromSeconds(1));

    public static Regex Pattern(string pattern) => new(pattern, RegexOptions.None, TimeSpan.FromSeconds(1));

    public ILocator Field(string label) => Page.GetByLabel(Label(label));

    public ILocator Dialog(string name) => Page.GetByRole(AriaRole.Dialog, new PageGetByRoleOptions { Name = name });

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
        _accessibilityFindings.ShouldBeEmpty(string.Join(Environment.NewLine, _accessibilityFindings));
    }

    public async Task UseVirtualAuthenticatorAsync()
    {
        var session = await _context.NewCDPSessionAsync(Page);
        await session.SendAsync("WebAuthn.enable", new Dictionary<string, object>(StringComparer.Ordinal) { ["enableUI"] = false });
        await session.SendAsync("WebAuthn.addVirtualAuthenticator", new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["options"] = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["protocol"] = "ctap2",
                ["transport"] = "internal",
                ["hasResidentKey"] = true,
                ["hasUserVerification"] = true,
                ["isUserVerified"] = true,
                ["automaticPresenceSimulation"] = true,
            },
        });
    }

    public async Task SwitchLanguageAsync(string language)
    {
        if (string.Equals(await Page.Locator("html").GetAttributeAsync("lang"), language, StringComparison.Ordinal))
        {
            return;
        }

        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { NameRegex = new Regex("^(?:Sprache|Language) ", RegexOptions.None, TimeSpan.FromSeconds(1)), IncludeHidden = true })
            .DispatchEventAsync("click");
        var nativeName = string.Equals(language, "en", StringComparison.Ordinal) ? "English" : "Deutsch";
        await Page.GetByRole(AriaRole.Menuitem, new PageGetByRoleOptions { Name = nativeName, Exact = true }).ClickAsync();
        await Assertions.Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", language);
    }

    public async Task ScreenshotEveryLookAsync(string name, bool fullPage = true)
    {
        var startSize = Page.ViewportSize;
        var startLanguage = await Page.Locator("html").GetAttributeAsync("lang") ?? "de-CH";
        foreach (var (language, device) in Looks)
        {
            await SwitchLanguageAsync(language);
            var size = Viewports[device];
            await Page.SetViewportSizeAsync(size.Width, size.Height);
            await Page.WaitForFunctionAsync("width => window.innerWidth === width", size.Width);
            await Page.WaitForTimeoutAsync(250);
            await ShootAsync($"{name}-{language}-{device}", fullPage);
        }

        await SwitchLanguageAsync(startLanguage);
        if (startSize is not null)
        {
            await Page.SetViewportSizeAsync(startSize.Width, startSize.Height);
        }
    }

    public Task ScreenshotAsync(string name, bool fullPage = true) => ShootAsync($"{name}-{_look}", fullPage);

    private async Task ShootAsync(string file, bool fullPage)
    {
        var folder = RepositoryFiles.PathOf("artifacts", "screenshots");
        Directory.CreateDirectory(folder);
        var size = Page.ViewportSize ?? throw new InvalidOperationException("The page has no viewport.");
        await CheckAccessibilityAsync(folder, file);
        var height = fullPage ? await Page.EvaluateAsync<int>("() => document.documentElement.scrollHeight") : size.Height;
        if (height > size.Height)
        {
            await Page.SetViewportSizeAsync(size.Width, height);
            await Page.WaitForFunctionAsync("height => window.innerHeight === height", height);
        }

        await Page.ScreenshotAsync(new PageScreenshotOptions
        {
            Path = Path.Combine(folder, $"{file}.png"),
            Animations = ScreenshotAnimations.Disabled,
        });

        if (height > size.Height)
        {
            await Page.SetViewportSizeAsync(size.Width, size.Height);
        }
    }

    private async Task CheckAccessibilityAsync(string folder, string file)
    {
        await Page.EvaluateAsync(AnimationsFinished);
        var result = await Page.RunAxe(new AxeRunOptions
        {
            RunOnly = new RunOnlyOptions { Type = "tag", Values = [.. AccessibilityRules] },
        });
        var found = result.Violations
            .SelectMany(rule => rule.Nodes.Select(node => $"{file}: {rule.Id} at {node.Target}: {string.Join("; ", node.Any.Concat(node.All).Concat(node.None).Select(check => check.Message))} {node.Html} ({rule.HelpUrl})"))
            .ToList();
        if (found.Count > 0)
        {
            await File.WriteAllLinesAsync(Path.Combine(folder, $"{file}.axe.txt"), found);
            _accessibilityFindings.AddRange(found);
        }
    }

    public async ValueTask DisposeAsync() => await _context.DisposeAsync();
}
