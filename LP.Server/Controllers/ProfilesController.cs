using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using LP.Common;
using LP.Entity;
using LP.Server.DTO.Profiles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LP.Server.Controllers;

/// <summary>
/// Публичный каталог демо-профилей. Новой сущности нет: демо-профилем считается
/// обычный User, созданный раньше даты из Profiles:DemoCutoffDate. Приватная
/// лента /vote и данные пользователей (email, точный день рождения, токены и т.д.)
/// в ответ не попадают.
/// </summary>
[ApiController]
[Route("Profiles")]
public sealed class ProfilesController : ControllerBase
{
    private const string AdminUsername = "admin";
    private const int MinDemoAge = 18;
    private const int MaxDemoAge = 100;

    /// <summary>
    /// В sitemap попадает только каталог и первые по дате создания анкеты.
    /// Остальные профили остаются доступны с каталога и по прямым ссылкам.
    /// </summary>
    private const int SitemapProfileLimit = 50;

    private readonly ApplicationContext _context;
    private readonly IConfiguration _configuration;

    public ProfilesController(ApplicationContext context, IConfiguration configuration)
    {
        _context = context;
        _configuration = configuration;
    }

    /// <summary>
    /// Список демо-профилей для публичной страницы /profiles.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("public")]
    public async Task<ActionResult<IReadOnlyList<PublicProfileListItemDto>>> PublicList(
        [FromQuery] string? city,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 30)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var rows = await LoadDemoRowsAsync(city);
        var pageRows = rows.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        var details = await BuildDetailsAsync(pageRows);

        return Ok(details.Select(ToListItem).ToList());
    }

    /// <summary>
    /// Публичная страница демо-профиля по стабильному slug.
    /// Идентификатор пользователя зашит в конец slug, поэтому имя в анкете
    /// может меняться без риска потерять уже проиндексированную ссылку.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("public/{slug}")]
    public async Task<ActionResult<PublicProfileDetailDto>> PublicDetail(string slug)
    {
        var userId = ParseUserId(slug);
        if (userId is null)
        {
            return NotFound();
        }

        var rows = await LoadDemoRowsAsync(null, userId.Value);
        var row = rows.FirstOrDefault();
        if (row is null)
        {
            return NotFound();
        }

        var details = await BuildDetailsAsync([row]);
        return Ok(details[0]);
    }

    /// <summary>
    /// Динамический sitemap публичных демо-профилей.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("sitemap.xml")]
    public async Task<IActionResult> Sitemap()
    {
        var baseUrl = (_configuration["Profiles:SiteBaseUrl"]
                       ?? _configuration["Events:SiteBaseUrl"]
                       ?? "https://made4love.ru").TrimEnd('/');

        var rows = await LoadDemoRowsAsync(null, limit: SitemapProfileLimit);

        var builder = new StringBuilder();
        builder.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        builder.AppendLine("<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">");
        builder.AppendLine(
            $"  <url><loc>{EscapeXml(baseUrl + "/profiles")}</loc><changefreq>weekly</changefreq><priority>0.7</priority></url>");

        foreach (var row in rows)
        {
            var slug = BuildSlug(row.Name, row.Id);
            builder.AppendLine("  <url>");
            builder.AppendLine($"    <loc>{EscapeXml(baseUrl + "/profiles/" + slug)}</loc>");
            builder.AppendLine("    <changefreq>monthly</changefreq>");
            builder.AppendLine("    <priority>0.6</priority>");
            builder.AppendLine("  </url>");
        }

        builder.AppendLine("</urlset>");

        return Content(builder.ToString(), "application/xml; charset=utf-8");
    }

    /// <summary>
    /// Отбираем только старые, заполненные и не приостановленные анкеты.
    /// Дата registration/created наружу не отдаётся — используется только как фильтр.
    /// </summary>
    private async Task<List<DemoProfileRow>> LoadDemoRowsAsync(
        string? city,
        Guid? userId = null,
        int? limit = null)
    {
        var cutoffUtc = ReadDemoCutoffUtc();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var minBirthday = today.AddYears(-MaxDemoAge);
        var maxBirthday = today.AddYears(-MinDemoAge);

        var query = from user in _context.Users.AsNoTracking()
                    join profile in _context.Profiles.AsNoTracking()
                        on user.Id equals profile.UserId into joinedProfiles
                    from p in joinedProfiles.DefaultIfEmpty()
                    where user.Username != AdminUsername
                          && user.Created != null
                          && user.Created < cutoffUtc
                          && user.Birthday >= minBirthday
                          && user.Birthday <= maxBirthday
                          && !user.IsPaused
                          && user.Caption != null
                          && user.Caption != string.Empty
                    select new DemoProfileRow
                    {
                        Id = user.Id,
                        Name = user.Caption!.Trim(),
                        Birthday = user.Birthday,
                        CityId = p != null ? p.CityId : Guid.Empty,
                        Description = p != null ? p.Description : string.Empty,
                        Created = user.Created!.Value,
                        MainPhotoId = _context.PhotoMain
                            .AsNoTracking()
                            .Where(pm => EF.Property<Guid>(pm, "UserId") == user.Id)
                            .Select(pm => (Guid?)pm.PhotoId)
                            .FirstOrDefault(),
                        FirstPhotoId = _context.Photos
                            .AsNoTracking()
                            .Where(photo => EF.Property<Guid>(photo, "UserId") == user.Id)
                            .Select(photo => (Guid?)photo.Id)
                            .FirstOrDefault()
                    };

        if (userId.HasValue)
        {
            query = query.Where(row => row.Id == userId.Value);
        }

        query = query
            .OrderBy(row => row.Created)
            .ThenBy(row => row.Name)
            .ThenBy(row => row.Id);

        if (limit.HasValue)
        {
            query = query.Take(limit.Value);
        }

        var rows = await query.ToListAsync();

        if (rows.Count == 0)
        {
            return rows;
        }

        var cities = await LoadCitiesAsync(rows);
        foreach (var row in rows)
        {
            row.City = cities.TryGetValue(row.CityId, out var name) ? name : null;
        }

        if (!string.IsNullOrWhiteSpace(city))
        {
            var normalizedCity = city.Trim();
            rows = rows.Where(row => row.City == normalizedCity).ToList();
        }

        return rows;
    }

    private async Task<Dictionary<Guid, string>> LoadCitiesAsync(IReadOnlyList<DemoProfileRow> rows)
    {
        var ids = rows.Select(row => row.CityId).Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var cities = await _context.Cities
            .AsNoTracking()
            .Where(entity => ids.Contains(entity.Id))
            .Select(entity => new { entity.Id, entity.Name })
            .ToListAsync();

        return cities.ToDictionary(entity => entity.Id, entity => entity.Name);
    }

    private async Task<List<PublicProfileDetailDto>> BuildDetailsAsync(IReadOnlyList<DemoProfileRow> rows)
    {
        var interests = await LoadInterestsAsync(rows);

        return rows.Select(row =>
        {
            var profileInterests = interests.TryGetValue(row.Id, out var list) ? list : [];
            var age = ComputeAge(row.Birthday);

            return new PublicProfileDetailDto
            {
                Id = row.Id,
                Slug = BuildSlug(row.Name, row.Id),
                Name = row.Name,
                Age = age,
                City = row.City,
                Summary = BuildSummary(row, age, profileInterests),
                Description = NormalizeText(row.Description),
                PhotoId = row.MainPhotoId ?? row.FirstPhotoId,
                Interests = profileInterests,
                IsDemo = true,
                AiGenerated = true
            };
        }).ToList();
    }

    private async Task<Dictionary<Guid, string[]>> LoadInterestsAsync(IReadOnlyList<DemoProfileRow> rows)
    {
        var ids = rows.Select(row => row.Id).ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var interests = await _context.UserInterests
            .AsNoTracking()
            .Where(link => ids.Contains(EF.Property<Guid>(link, "UserId")))
            .OrderBy(link => link.Order)
            .ThenBy(link => link.Interest.Name)
            .Select(link => new
            {
                UserId = EF.Property<Guid>(link, "UserId"),
                link.Interest.Name
            })
            .ToListAsync();

        return interests
            .GroupBy(item => item.UserId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(item => item.Name).Distinct().ToArray());
    }

    /// <summary>
    /// Если дата не задана или некорректна — каталог не публикует ни один профиль.
    /// </summary>
    private DateTime ReadDemoCutoffUtc()
    {
        var raw = _configuration["Profiles:DemoCutoffDate"];

        if (DateTime.TryParse(
                raw,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var cutoff))
        {
            return DateTime.SpecifyKind(cutoff, DateTimeKind.Utc);
        }

        return DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc);
    }

    private static Guid? ParseUserId(string slug)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            return null;
        }

        var token = slug.Split('-').Last();
        return Guid.TryParseExact(token, "N", out var userId) ? userId : null;
    }

    private static string BuildSlug(string name, Guid userId) =>
        $"{SlugHelper.Slugify(name, "demo")}-{userId.ToString("N")}";

    private static int ComputeAge(DateOnly birthday)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var age = today.Year - birthday.Year;

        if (today < birthday.AddYears(age))
        {
            age--;
        }

        return age;
    }

    /// <summary>
    /// Краткое, но информативное представление анкеты для карточек каталога и SEO.
    /// Описание здесь не повторяется: в нём есть только возраст, город и интересы.
    /// </summary>
    private static string BuildSummary(DemoProfileRow row, int age, IReadOnlyList<string> interests)
    {
        var sentences = new List<string>
        {
            string.IsNullOrWhiteSpace(row.City)
                ? $"{row.Name} — {AgeText(age)}."
                : $"{row.Name} — {AgeText(age)}, город {row.City}."
        };

        if (interests.Count > 0)
        {
            var top = interests.Take(5).ToArray();
            var names = top.Length > 1
                ? string.Join(", ", top[..^1]) + " и " + top[^1]
                : top[0];

            sentences.Add($"В анкете отмечены интересы: {names}.");
        }
        else
        {
            sentences.Add("Интересы в анкете не указаны.");
        }

        // Берём не больше двух предложений исходного описания, чтобы итог был 3–5 предложений.
        foreach (var sentence in SplitSentences(NormalizeText(row.Description)).Take(2))
        {
            sentences.Add(sentence);
        }

        //sentences.Add(
        //    "Это демо-профиль, созданный ИИ: анкета нужна только для демонстрации и не участвует в ленте знакомств.");

        return string.Join(" ", sentences.Take(5));
    }

    private static IEnumerable<string> SplitSentences(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            yield break;
        }

        foreach (Match match in Regex.Matches(text, @"[^.!?]+[.!?]*"))
        {
            var sentence = match.Value.Trim();
            if (sentence.Length == 0)
            {
                continue;
            }

            if (!sentence.EndsWith('.') && !sentence.EndsWith('!') && !sentence.EndsWith('?'))
            {
                sentence += ".";
            }

            yield return sentence;
        }
    }

    private static string AgeText(int age)
    {
        var lastTwo = age % 100;
        var lastOne = age % 10;

        if (lastTwo is >= 11 and <= 14)
        {
            return $"{age} лет";
        }

        return lastOne switch
        {
            1 => $"{age} год",
            2 or 3 or 4 => $"{age} года",
            _ => $"{age} лет"
        };
    }

    private static string NormalizeText(string? value) =>
        (value ?? string.Empty)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();

    private static string TruncateText(string text, int maxLength)
    {
        if (text.Length <= maxLength)
        {
            return text;
        }

        var separator = text.LastIndexOf(' ', maxLength);
        if (separator < maxLength / 2)
        {
            separator = maxLength;
        }

        return text[..separator].TrimEnd() + "…";
    }

    private static PublicProfileListItemDto ToListItem(PublicProfileDetailDto detail) =>
        new()
        {
            Id = detail.Id,
            Slug = detail.Slug,
            Name = detail.Name,
            Age = detail.Age,
            City = detail.City,
            Summary = detail.Summary,
            PhotoId = detail.PhotoId,
            Interests = detail.Interests,
            IsDemo = detail.IsDemo,
            AiGenerated = detail.AiGenerated
        };

    private static string EscapeXml(string value) =>
        value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("'", "&apos;", StringComparison.Ordinal);

    private sealed class DemoProfileRow
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public DateOnly Birthday { get; set; }
        public Guid CityId { get; set; }
        public string? City { get; set; }
        public string Description { get; set; } = string.Empty;
        public DateTime Created { get; set; }
        public Guid? MainPhotoId { get; set; }
        public Guid? FirstPhotoId { get; set; }
    }
}
