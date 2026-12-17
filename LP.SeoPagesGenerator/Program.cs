using System.Net.Http.Json;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

var options = Args.Parse(args);
var config = AppConfig.Load();
var distDir = ResolveDistDir(options.DistDir ?? config.DistDir);
if (distDir is null)
{
    System.Console.Error.WriteLine("[seo] Не найден собранный index.html. Укажите путь в appsettings.json (SeoGenerator:DistDir) или аргументом --dist.");
    return 1;
}

var templatePath = Path.Combine(distDir, "index.html");
var template = await File.ReadAllTextAsync(templatePath, Encoding.UTF8);
var site = "https://made4love.ru";

var pages = new List<PageDef>
{
    new(
        Path: "/about",
        Output: "about/index.html",
        Title: "О сервисе Made4Love — знакомства для серьёзных отношений",
        Description: "Узнайте, как работает Made4Love: бесплатные знакомства, проверка совместимости, живой чат и денежный приз за свадьбу.",
        Robots: "index,follow",
        H1: "О сервисе Made4Love",
        Paragraphs:
        [
            "Made4Love — сервис знакомств для людей, которые ищут настоящую близость, а не бесконечные свайпы. Мы помогаем находить людей со схожими ценностями и целями.",
            "Весь функционал сервиса бесплатный: анкеты, проверка совместимости, живой чат и участие в событиях.",
            "Пара, нашедшая друг друга на Made4Love и официально зарегистрировавшая брак, получает денежный приз от сервиса."
        ]),
    new(
        Path: "/events",
        Output: "events/index.html",
        Title: "События и знакомства в городах — Made4Love",
        Description: "Городские события Made4Love: идеи для знакомств, встречи и активности для людей, которые ищут серьёзные отношения.",
        Robots: "index,follow",
        H1: "События для знакомств",
        Paragraphs:
        [
            "Раздел событий Made4Love собирает городские встречи и активности, которые помогают знакомиться вживую и находить близких по духу людей.",
            "Следите за событиями в вашем городе и используйте Made4Love как удобную точку старта для знакомств и общения."
        ]),
    new(
        Path: "/journal",
        Output: "journal/index.html",
        Title: "Журнал Made4Love — отношения, города и события",
        Description: "Журнал Made4Love: разборы, городские подборки и материалы о знакомствах и отношениях. Редакция проверяет каждый текст и указывает источник.",
        Robots: "index,follow",
        H1: "Журнал Made4Love",
        Paragraphs:
        [
            "Материалы о том, как знакомиться спокойно и осознанно: городские разборы, идеи для первых встреч и разговоры об отношениях.",
            "Публикуем тексты, которые помогают лучше понять себя и другого человека. Новости всегда сопровождаем ссылкой на источник."
        ]),
    new(
        Path: "/profiles",
        Output: "profiles/index.html",
        Title: "Анкеты для знакомств — Made4Love",
        Description: "Открытые анкеты Made4Love: примеры профилей людей, которые ищут общение, дружбу и серьёзные отношения.",
        Robots: "index,follow",
        H1: "Анкеты для знакомств",
        Paragraphs:
        [
            "В этом разделе собраны открытые анкеты Made4Love. Это примеры профилей людей, которые ищут общение, дружбу и серьёзные отношения.",
            "Каждая анкета показывает интересы, город и формат знакомств, чтобы вам было проще представить, как устроен сервис."
        ]),
    new(
        Path: "/404",
        Output: "404.html",
        Title: "Страница не найдена — Made4Love",
        Description: "Такой страницы нет на Made4Love. Перейдите на главную, чтобы продолжить знакомство с сервисом.",
        Robots: "noindex,follow",
        H1: "Страница не найдена",
        Paragraphs:
        [
            "Похоже, ссылка устарела или страница была удалена.",
            "Вернитесь на главную страницу Made4Love, чтобы найти нужный раздел."
        ])
};

foreach (var page in pages)
{
    var html = RenderPage(template, site, page);
    var outputPath = Path.Combine(distDir, page.Output.Replace('/', Path.DirectorySeparatorChar));
    Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
    await File.WriteAllTextAsync(outputPath, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    Console.WriteLine($"[seo] Создано: {outputPath}");
}

var articlesCount = await GenerateJournalArticlePagesAsync(distDir, template, site, options.ApiBase);
Console.WriteLine($"[seo] Готово. Статические страницы созданы в {distDir}. Статей журнала: {articlesCount}");

Console.ReadKey();

return 0;

static string? ResolveDistDir(string? distArg)
{
    if (!string.IsNullOrWhiteSpace(distArg))
    {
        var candidate = Path.GetFullPath(distArg);
        return File.Exists(Path.Combine(candidate, "index.html")) ? candidate : null;
    }

    var cwd = Directory.GetCurrentDirectory();
    string[] candidates =
    [
        Path.Combine(cwd, "dist", "LP.Client", "browser"),
        Path.Combine(cwd, "dist", "LP.Client"),
        Path.Combine(cwd, "dist"),
        Path.Combine(cwd, "LP.Client", "dist", "LP.Client", "browser"),
    ];

    foreach (var c in candidates)
    {
        if (File.Exists(Path.Combine(c, "index.html")))
            return c;
    }

    return null;
}

static string EscapeHtml(string? value) =>
    (value ?? string.Empty)
        .Replace("&", "&amp;")
        .Replace("<", "&lt;")
        .Replace(">", "&gt;")
        .Replace("\"", "&quot;")
        .Replace("'", "&#39;");

static string StripTags(string? value)
{
    if (string.IsNullOrEmpty(value)) return string.Empty;
    var noTags = Regex.Replace(value, "<[^>]*>", " ", RegexOptions.Singleline);
    return Regex.Replace(noTags, "\\s+", " ").Trim();
}

static string Truncate(string? value, int maxLength)
{
    var text = (value ?? string.Empty).Trim();
    if (text.Length <= maxLength) return text;
    return text[..Math.Max(0, maxLength - 1)].TrimEnd() + "…";
}

static string? ToIsoDate(string? value)
{
    if (string.IsNullOrWhiteSpace(value)) return null;
    if (DateTimeOffset.TryParse(value, out var dto))
        return dto.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:sszzz");
    return null;
}

static string ReplaceOrWarn(string html, Regex regex, string replacement, string label)
{
    if (!regex.IsMatch(html))
    {
        System.Console.Error.WriteLine($"[seo] Не найден фрагмент для замены: {label}");
        return html;
    }
    return regex.Replace(html, replacement, 1);
}

static string RenderPage(string template, string site, PageDef page)
{
    var url = $"{site}{(page.Path == "/" ? "/" : page.Path)}";
    var html = template;

    html = ReplaceOrWarn(html, new Regex("<html\\s+lang=\"[^\"]*\"[^>]*>", RegexOptions.IgnoreCase), "<html lang=\"ru\">", "html[lang]");
    html = ReplaceOrWarn(html, new Regex("<title>.*?</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline), $"<title>{EscapeHtml(page.Title)}</title>", "title");
    html = ReplaceOrWarn(html, new Regex("<meta\\s+name=\"description\"\\s+content=\"[^\"]*\">", RegexOptions.IgnoreCase), $"<meta name=\"description\" content=\"{EscapeHtml(page.Description)}\">", "meta description");
    html = ReplaceOrWarn(html, new Regex("<meta\\s+name=\"robots\"\\s+content=\"[^\"]*\">", RegexOptions.IgnoreCase), $"<meta name=\"robots\" content=\"{EscapeHtml(page.Robots)}\">", "meta robots");
    html = ReplaceOrWarn(html, new Regex("<link\\s+rel=\"canonical\"\\s+href=\"[^\"]*\">", RegexOptions.IgnoreCase), $"<link rel=\"canonical\" href=\"{EscapeHtml(url)}\">", "canonical");
    html = ReplaceOrWarn(html, new Regex("<meta\\s+property=\"og:title\"\\s+content=\"[^\"]*\">", RegexOptions.IgnoreCase), $"<meta property=\"og:title\" content=\"{EscapeHtml(page.Title)}\">", "og:title");
    html = ReplaceOrWarn(html, new Regex("<meta\\s+property=\"og:description\"\\s+content=\"[^\"]*\">", RegexOptions.IgnoreCase), $"<meta property=\"og:description\" content=\"{EscapeHtml(page.Description)}\">", "og:description");
    html = ReplaceOrWarn(html, new Regex("<meta\\s+property=\"og:url\"\\s+content=\"[^\"]*\">", RegexOptions.IgnoreCase), $"<meta property=\"og:url\" content=\"{EscapeHtml(url)}\">", "og:url");
    html = ReplaceOrWarn(html, new Regex("<meta\\s+property=\"og:type\"\\s+content=\"[^\"]*\">", RegexOptions.IgnoreCase), $"<meta property=\"og:type\" content=\"{EscapeHtml(page.OgType ?? "website")}\">", "og:type");
    if (!string.IsNullOrWhiteSpace(page.Image))
    {
        html = ReplaceOrWarn(html, new Regex("<meta\\s+property=\"og:image\"\\s+content=\"[^\"]*\">", RegexOptions.IgnoreCase), $"<meta property=\"og:image\" content=\"{EscapeHtml(page.Image)}\">", "og:image");
        html = ReplaceOrWarn(html, new Regex("<meta\\s+name=\"twitter:image\"\\s+content=\"[^\"]*\">", RegexOptions.IgnoreCase), $"<meta name=\"twitter:image\" content=\"{EscapeHtml(page.Image)}\">", "twitter:image");
    }
    html = ReplaceOrWarn(html, new Regex("<meta\\s+name=\"twitter:title\"\\s+content=\"[^\"]*\">", RegexOptions.IgnoreCase), $"<meta name=\"twitter:title\" content=\"{EscapeHtml(page.Title)}\">", "twitter:title");
    html = ReplaceOrWarn(html, new Regex("<meta\\s+name=\"twitter:description\"\\s+content=\"[^\"]*\">", RegexOptions.IgnoreCase), $"<meta name=\"twitter:description\" content=\"{EscapeHtml(page.Description)}\">", "twitter:description");

    var jsonLd = new JsonArray(
        new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "WebPage",
            ["name"] = page.Title,
            ["url"] = url,
            ["description"] = page.Description,
            ["isPartOf"] = new JsonObject { ["@id"] = $"{site}/#website" },
            ["inLanguage"] = "ru-RU"
        }
    );

    if (page.JsonLd is { Count: > 0 })
    {
        jsonLd = new JsonArray();
        foreach (var node in page.JsonLd)
            jsonLd.Add(node.DeepClone());
    }

    var jsonLdString = jsonLd.ToJsonString(new JsonSerializerOptions
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false
    });

    var jsonLdScript = $"<script type=\"application/ld+json\">{jsonLdString}</script>";
    html = ReplaceOrWarn(html, new Regex("<script\\s+type=\"application/ld\\+json\">[\\s\\S]*?</script>", RegexOptions.IgnoreCase), jsonLdScript, "json-ld");

    var paragraphsHtml = string.Join("\n      ", page.Paragraphs.Select(p => $"<p>{EscapeHtml(p)}</p>"));
    var shell = $@"    <div class=""seo-shell"">
      <h1>{EscapeHtml(page.H1)}</h1>
      {paragraphsHtml}
      <nav aria-label=""Основные страницы"">
        <a href=""/"">Главная</a>
        <a href=""/about"">О сервисе</a>
        <a href=""/events"">События</a>
        <a href=""/journal"">Журнал</a>
        <a href=""/auth"">Создать анкету</a>
      </nav>
    </div>";

    html = ReplaceOrWarn(html, new Regex("<div\\s+class=\"seo-shell\">[\\s\\S]*?</nav>\\s*</div>", RegexOptions.IgnoreCase), shell, "seo-shell");
    return html;
}

static async Task<int> GenerateJournalArticlePagesAsync(string distDir, string template, string site, string? apiBaseArg)
{
    var apiBase = (apiBaseArg
        ?? Environment.GetEnvironmentVariable("JOURNAL_API_BASE_URL")
        ?? Environment.GetEnvironmentVariable("SEO_API_BASE_URL")
        ?? AppConfig.Load().ApiBase
        ?? $"{site}/api").TrimEnd('/');

    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

    var items = new List<JournalArticle>();
    try
    {
        var page = 1;
        const int pageSize = 100;
        while (true)
        {
            var listUrl = $"{apiBase}/Journal/public?page={page}&pageSize={pageSize}";
            var payload = await http.GetFromJsonAsync<JournalListResponse>(listUrl, jsonOptions);
            var chunk = payload?.Items ?? [];
            if (chunk.Count == 0) break;
            items.AddRange(chunk);
            if (items.Count >= (payload?.TotalCount ?? items.Count) || chunk.Count < pageSize) break;
            page++;
        }
    }
    catch (Exception ex)
    {
        System.Console.Error.WriteLine($"[seo] Не удалось получить список статей журнала: {ex.Message}");
        return 0;
    }

    if (items.Count == 0)
    {
        System.Console.Error.WriteLine("[seo] Список статей журнала пуст, HTML-страницы статей не созданы.");
        return 0;
    }

    var created = 0;
    foreach (var item in items)
    {
        if (string.IsNullOrWhiteSpace(item.Slug) || string.IsNullOrWhiteSpace(item.Title))
            continue;

        JournalArticle article = item;
        try
        {
            var detail = await http.GetFromJsonAsync<JournalArticle>($"{apiBase}/Journal/public/{Uri.EscapeDataString(item.Slug)}", jsonOptions);
            if (detail is not null) article = detail;
        }
        catch (Exception ex)
        {
            System.Console.Error.WriteLine($"[seo] Не удалось получить статью {item.Slug}, использую данные списка: {ex.Message}");
        }

        var page = BuildJournalArticlePage(site, article);
        var html = RenderPage(template, site, page);
        var outputPath = Path.Combine(distDir, page.Output.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        await File.WriteAllTextAsync(outputPath, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        Console.WriteLine($"[seo] Создано: {outputPath}");
        created++;
    }

    return created;
}

static List<string> BodyToParagraphs(string? body)
{
    var raw = (body ?? string.Empty).Replace("\r\n", "\n").Trim();
    if (raw.Length == 0) return [];

    if (Regex.IsMatch(raw, "<[a-z][\\s\\S]*>", RegexOptions.IgnoreCase))
    {
        return Regex.Split(raw, "</(?:p|div|li|h[1-6]|article|section|blockquote)>", RegexOptions.IgnoreCase)
            .Select(StripTags)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Take(12)
            .ToList();
    }

    return Regex.Split(raw, "\\n{2,}")
        .Select(p => Regex.Replace(p, "\\n", " ").Trim())
        .Where(s => !string.IsNullOrWhiteSpace(s))
        .Take(12)
        .ToList();
}

static PageDef BuildJournalArticlePage(string site, JournalArticle article)
{
    var url = $"{site}/journal/{article.Slug}";
    var bodyParagraphs = BodyToParagraphs(article.Body);
    var description = Truncate(StripTags(article.Summary ?? bodyParagraphs.FirstOrDefault() ?? article.Title), 160);
    var publishedAt = ToIsoDate(article.PublishedAt);
    var updatedAt = ToIsoDate(article.UpdatedAt) ?? publishedAt;
    var image = article.HeroImageUrl ?? $"{site}/assets/social-preview.jpg";

    var paragraphs = new[] { article.Summary }.Concat(bodyParagraphs)
        .Select(StripTags)
        .Where(s => !string.IsNullOrWhiteSpace(s))
        .Distinct()
        .Take(8)
        .ToList();
    if (paragraphs.Count == 0) paragraphs.Add("Материал журнала Made4Love.");

    var jsonLd = new JsonArray(
        new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "Article",
            ["headline"] = article.Title,
            ["description"] = string.IsNullOrWhiteSpace(description) ? null : description,
            ["image"] = !string.IsNullOrWhiteSpace(image) ? new JsonArray(image) : null,
            ["datePublished"] = publishedAt,
            ["dateModified"] = updatedAt,
            ["author"] = new JsonObject
            {
                ["@type"] = "Organization",
                ["name"] = string.IsNullOrWhiteSpace(article.AuthorName) ? "Редакция Made4Love" : article.AuthorName
            },
            ["publisher"] = new JsonObject { ["@id"] = $"{site}/#organization" },
            ["mainEntityOfPage"] = url,
            ["url"] = url,
            ["inLanguage"] = "ru-RU",
            ["isPartOf"] = new JsonObject { ["@id"] = $"{site}/#website" }
        }
    );

    return new PageDef(
        Path: $"/journal/{article.Slug}",
        Output: $"journal/{article.Slug}/index.html",
        Title: $"{article.Title} — Журнал Made4Love",
        Description: string.IsNullOrWhiteSpace(description) ? "Статья журнала Made4Love о знакомствах, отношениях и общении." : description,
        Robots: "index,follow",
        H1: article.Title ?? "Статья журнала",
        Paragraphs: paragraphs,
        OgType: "article",
        Image: string.IsNullOrWhiteSpace(article.HeroImageUrl) ? null : article.HeroImageUrl,
        JsonLd: [jsonLd[0]!.AsObject()]
    );
}

internal sealed record PageDef(
    string Path,
    string Output,
    string Title,
    string Description,
    string Robots,
    string H1,
    IReadOnlyList<string> Paragraphs,
    string? OgType = null,
    string? Image = null,
    IReadOnlyList<JsonObject>? JsonLd = null);

internal sealed record JournalArticle(
    string? Slug,
    string? Title,
    string? Summary,
    string? Body,
    string? HeroImageUrl,
    string? AuthorName,
    string? PublishedAt,
    string? UpdatedAt);

internal sealed record JournalListResponse(List<JournalArticle>? Items, int TotalCount);

internal static class Args
{
    public static (string? DistDir, string? ApiBase) Parse(string[] args)
    {
        string? dist = null;
        string? api = null;
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a == "--dist" && i + 1 < args.Length) dist = args[++i];
            else if (a.StartsWith("--dist=")) dist = a["--dist=".Length..];
            else if (a == "--api" && i + 1 < args.Length) api = args[++i];
            else if (a.StartsWith("--api=")) api = a["--api=".Length..];
        }
        return (dist, api);
    }
}

internal sealed record AppConfig(string? DistDir, string? ApiBase)
{
    public static AppConfig Load()
    {
        try
        {
            var baseDir = AppContext.BaseDirectory;
            var path = System.IO.Path.Combine(baseDir, "appsettings.json");
            if (!System.IO.File.Exists(path))
            {
                // fallback: current directory
                path = System.IO.Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json");
            }
            if (!System.IO.File.Exists(path)) return new AppConfig(null, null);

            using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("SeoGenerator", out var section) || section.ValueKind != JsonValueKind.Object)
                return new AppConfig(null, null);

            string? dist = section.TryGetProperty("DistDir", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
            string? api = section.TryGetProperty("ApiBase", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null;
            if (string.IsNullOrWhiteSpace(dist)) dist = null;
            if (string.IsNullOrWhiteSpace(api)) api = null;
            return new AppConfig(dist, api);
        }
        catch
        {
            return new AppConfig(null, null);
        }
    }
}
