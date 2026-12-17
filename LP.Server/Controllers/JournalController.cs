using LP.Entity;
using LP.Server.DTO.Journal;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using System.Security.Cryptography;
using System.Text;

namespace LP.Server.Controllers;

/// <summary>
/// Публичный журнал Made4Love: только опубликованные и проверенные материалы.
/// </summary>
[ApiController]
[Route("Journal")]
public sealed class JournalController : RedisController
{
    private const string CacheVersionKey = "journal:cache-version";
    private readonly IConfiguration _configuration;

    public JournalController(ApplicationContext context, IDistributedCache cache, IConfiguration configuration)
        : base(cache, context, "journal:all")
    {
        _configuration = configuration;
    }

    [AllowAnonymous]
    [HttpGet("public")]
    public async Task<ActionResult<PublicNewsPagedDto>> PublicList(
        [FromQuery] string? topic,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 30,
        [FromQuery] int? offset = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        // offset явно задаёт окно выборки; без него сохраняем обычную page/pageSize-пагинацию
        var skip = Math.Max(0, offset ?? (page - 1) * pageSize);
        var normalizedTopic = string.IsNullOrWhiteSpace(topic) ? "all" : topic.Trim().ToLowerInvariant();
        var version = await GetCacheVersionAsync();
        var cacheKey = $"journal:v{version}:list:{normalizedTopic}:{page}:{pageSize}:{skip}";

        var payload = await GetFromCacheSafeAsync<PublicNewsPagedDto>(cacheKey, async () =>
        {
            var query = _context.NewsItems
                .AsNoTracking()
                .Where(item => item.Status == NewsStatus.Published);

            if (!string.IsNullOrWhiteSpace(topic))
            {
                var topicFilter = topic.Trim();
                query = query.Where(item => item.Topic == topicFilter);
            }

            var totalCount = await query.CountAsync();
            var rows = await query
                .OrderByDescending(item => item.PublishedAt ?? item.CreatedAt)
                .Skip(skip)
                .Take(pageSize)
                .Select(item => new
                {
                    item.Id,
                    item.Slug,
                    item.Title,
                    item.Summary,
                    item.Topic,
                    item.Tags,
                    item.City,
                    item.HeroImageUrl,
                    item.AuthorName,
                    item.AiGenerated,
                    item.PublishedAt
                })
                .ToListAsync();

            return new PublicNewsPagedDto
            {
                TotalCount = totalCount,
                Items = rows
                    .Select(item => new PublicNewsListItemDto
                    {
                        Id = item.Id,
                        Slug = item.Slug,
                        Title = item.Title,
                        Summary = item.Summary,
                        Topic = item.Topic,
                        Tags = SplitTags(item.Tags),
                        City = item.City,
                        HeroImageUrl = item.HeroImageUrl,
                        AuthorName = item.AuthorName,
                        AiGenerated = item.AiGenerated,
                        PublishedAt = ToUtc(item.PublishedAt)
                    })
                    .ToList()
            };
        }, TimeSpan.FromMinutes(10));

        return Ok(payload);
    }

    [HttpGet("public/{slug}")]
    public async Task<ActionResult<PublicNewsDetailDto>> PublicDetail(string slug)
    {
        var version = await GetCacheVersionAsync();
        var cacheKey = $"journal:v{version}:detail:{slug.Trim().ToLowerInvariant()}";

        var item = await GetFromCacheSafeAsync<PublicNewsDetailDto?>(cacheKey, async () =>
        {
            var news = await _context.NewsItems
                .AsNoTracking()
                .FirstOrDefaultAsync(item => item.Slug == slug && item.Status == NewsStatus.Published);

            if (news is null)
            {
                return null;
            }

            return new PublicNewsDetailDto
            {
                Id = news.Id,
                Slug = news.Slug,
                Title = news.Title,
                Summary = news.Summary,
                Body = news.Body,
                Topic = news.Topic,
                Tags = SplitTags(news.Tags),
                City = news.City,
                HeroImageUrl = news.HeroImageUrl,
                ImageLicense = news.ImageLicense,
                AuthorName = news.AuthorName,
                AiGenerated = news.AiGenerated,
                SourceName = news.SourceName,
                SourceUrl = news.SourceUrl,
                OriginalTitle = news.OriginalTitle,
                SourcePublishedAt = ToUtc(news.SourcePublishedAt),
                PublishedAt = ToUtc(news.PublishedAt),
                UpdatedAt = ToUtc(news.UpdatedAt)
            };
        }, TimeSpan.FromMinutes(30));

        if (item is null)
        {
            return NotFound();
        }

        return Ok(item);
    }

    [HttpGet("sitemap.xml")]
    public async Task<IActionResult> Sitemap()
    {
        var version = await GetCacheVersionAsync();
        var cacheKey = $"journal:v{version}:sitemap";

        var xml = await GetFromCacheSafeAsync<string>(cacheKey, async () =>
        {
            var baseUrl = (_configuration["Journal:SiteBaseUrl"]
                           ?? _configuration["Events:SiteBaseUrl"]
                           ?? "https://made4love.ru").TrimEnd('/');

            var items = await _context.NewsItems
                .AsNoTracking()
                .Where(item => item.Status == NewsStatus.Published)
                .OrderByDescending(item => item.PublishedAt ?? item.CreatedAt)
                .Select(item => new { item.Slug, item.UpdatedAt })
                .ToListAsync();

            var builder = new StringBuilder();
            builder.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            builder.AppendLine("<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">");
            builder.AppendLine(
                $"  <url><loc>{EscapeXml(baseUrl + "/journal")}</loc><changefreq>daily</changefreq><priority>0.8</priority></url>");

            foreach (var item in items)
            {
                builder.AppendLine("  <url>");
                builder.AppendLine($"    <loc>{EscapeXml(baseUrl + "/journal/" + item.Slug)}</loc>");
                builder.AppendLine(
                    $"    <lastmod>{ToUtc(item.UpdatedAt)?.ToString("yyyy-MM-dd")}</lastmod>");
                builder.AppendLine("    <changefreq>monthly</changefreq>");
                builder.AppendLine("    <priority>0.7</priority>");
                builder.AppendLine("  </url>");
            }

            builder.AppendLine("</urlset>");
            return builder.ToString();
        }, TimeSpan.FromMinutes(30));

        return Content(xml, "application/xml; charset=utf-8");
    }

    [HttpPost("admin/cache/clear")]
    public async Task<IActionResult> ClearCache()
    {
        if (EnsureAdmin() is { } denied)
        {
            return denied;
        }

        var newVersion = DateTime.UtcNow.Ticks.ToString();
        await _cache.SetStringAsync(CacheVersionKey, newVersion, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(30)
        });

        return Ok(new { ok = true, version = newVersion });
    }

    private async Task<string> GetCacheVersionAsync()
    {
        try
        {
            var version = await _cache.GetStringAsync(CacheVersionKey);
            if (!string.IsNullOrWhiteSpace(version))
            {
                return version;
            }
        }
        catch
        {
            // Redis недоступен — используем дефолтную версию, запросы пойдут в БД.
        }

        return "1";
    }

    private ActionResult? EnsureAdmin()
    {
        var configuredKey = _configuration["Journal:AdminKey"];
        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            configuredKey = _configuration["Events:AdminKey"];
        }

        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            return StatusCode(503, new
            {
                error = "Админ-доступ не настроен. Задайте Journal:AdminKey (или Events:AdminKey)."
            });
        }

        var providedKey = Request.Headers["X-Admin-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(providedKey))
        {
            return Unauthorized(new { error = "Передайте X-Admin-Key." });
        }

        var expected = Encoding.UTF8.GetBytes(configuredKey);
        var actual = Encoding.UTF8.GetBytes(providedKey);

        if (expected.Length != actual.Length ||
            !CryptographicOperations.FixedTimeEquals(expected, actual))
        {
            return Unauthorized(new { error = "Неверный админ-ключ." });
        }

        return null;
    }

    private static DateTime? ToUtc(DateTime? value)
    {
        if (!value.HasValue)
        {
            return null;
        }

        return value.Value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.Value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value.Value, DateTimeKind.Utc)
        };
    }

    private static string[] SplitTags(string? tags)
    {
        return string.IsNullOrWhiteSpace(tags)
            ? []
            : tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static string EscapeXml(string value)
    {
        return value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("'", "&apos;", StringComparison.Ordinal);
    }
}
