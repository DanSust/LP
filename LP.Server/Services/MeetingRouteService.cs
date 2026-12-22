using LP.Entity;
using LP.Entity.Store;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace LP.Server.Services;

public interface IMeetingRouteService
{
    Task<MeetingRouteDto?> GetRouteAsync(Guid currentUserId, Guid partnerUserId, CancellationToken ct = default);
    Task<MeetingRouteDto?> SaveChoiceAsync(Guid currentUserId, Guid partnerUserId, string step, string optionId, CancellationToken ct = default);
}

/// <summary>
/// «Идеи для встречи»: 3 шага после взаимной симпатии.
/// Все тексты, варианты и выборы пары берутся из базы данных,
/// без точного адреса. Варианты одинаковы для обоих участников пары.
/// </summary>
public sealed class MeetingRouteService : IMeetingRouteService
{
    private readonly ApplicationContext _context;

    public MeetingRouteService(ApplicationContext context)
    {
        _context = context;
    }

    public async Task<MeetingRouteDto?> GetRouteAsync(Guid currentUserId, Guid partnerUserId, CancellationToken ct = default)
    {
        return await BuildRouteAsync(currentUserId, partnerUserId, ct);
    }

    public async Task<MeetingRouteDto?> SaveChoiceAsync(
        Guid currentUserId,
        Guid partnerUserId,
        string step,
        string optionId,
        CancellationToken ct = default)
    {
        var route = await BuildRouteAsync(currentUserId, partnerUserId, ct);
        if (route == null) return null;

        var normalizedStep = (step ?? string.Empty).Trim().ToLowerInvariant();
        var stepDto = route.Steps.FirstOrDefault(s => s.Key == normalizedStep);
        if (stepDto == null || !stepDto.Options.Any(o => o.Id == optionId))
            return null;

        var pair = OrderPair(currentUserId, partnerUserId);
        var existing = await _context.MeetingRouteChoices.FindAsync(
            new object[] { pair.Left, pair.Right, currentUserId, normalizedStep }, ct);

        if (existing == null)
        {
            _context.MeetingRouteChoices.Add(new MeetingRouteChoice
            {
                PairLeft = pair.Left,
                PairRight = pair.Right,
                UserId = currentUserId,
                Step = normalizedStep,
                OptionId = optionId,
                UpdatedAt = DateTime.UtcNow
            });
        }
        else
        {
            existing.OptionId = optionId;
            existing.UpdatedAt = DateTime.UtcNow;
        }

        await _context.SaveChangesAsync(ct);
        return await BuildRouteAsync(currentUserId, partnerUserId, ct);
    }

    private async Task<MeetingRouteDto?> BuildRouteAsync(Guid currentUserId, Guid partnerUserId, CancellationToken ct)
    {
        if (currentUserId == Guid.Empty || partnerUserId == Guid.Empty || currentUserId == partnerUserId)
            return null;

        if (await _context.IsBlockedEitherWayAsync(currentUserId, partnerUserId))
            return null;

        var options = await _context.MeetingRouteOptions
            .AsNoTracking()
            .Where(o => o.IsActive)
            .OrderBy(o => o.SortOrder)
            .ToListAsync(ct);

        var texts = await _context.MeetingRouteTexts
            .AsNoTracking()
            .ToDictionaryAsync(t => t.Code, t => t.Value, ct);

        if (options.Count == 0 || texts.Count == 0) return null;

        string Text(string code, string fallback = "") =>
            texts.TryGetValue(code, out var value) ? value : fallback;

        string Format(string template, params (string Key, string Value)[] values)
        {
            var result = template;
            foreach (var (key, value) in values)
                result = result.Replace("{" + key + "}", value, StringComparison.OrdinalIgnoreCase);
            return result;
        }

        MeetingRouteOptionDto ToDto(MeetingRouteOption option, params (string Key, string Value)[] values)
        {
            var title = CleanText(Format(option.Title, values), 140);
            var id = option.Code;

            // Одну строку справочника можно развернуть в несколько вариантов
            // (например, «Языки» и «Бег»). Для выбора им нужны разные стабильные ID.
            if (values.Length > 0)
            {
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(title)))[..8];
                var codePrefix = option.Code[..Math.Min(option.Code.Length, 55)];
                id = $"{codePrefix}:{hash}";
            }

            return new MeetingRouteOptionDto
            {
                Id = id,
                Title = title,
                Subtitle = CleanText(Format(option.Subtitle, values), 200)
            };
        }

        var ids = new[] { currentUserId, partnerUserId };

        var users = await _context.Users
            .AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.Caption })
            .ToListAsync(ct);

        var partnerName = users.FirstOrDefault(u => u.Id == partnerUserId)?.Caption?.Trim();
        if (string.IsNullOrWhiteSpace(partnerName))
            partnerName = Text("partner:fallback", "Собеседник");

        var profiles = await _context.Profiles
            .AsNoTracking()
            .Where(p => ids.Contains(p.UserId))
            .Select(p => new { p.UserId, p.CityId })
            .ToListAsync(ct);

        var cityIds = profiles.Select(p => p.CityId).Where(id => id != Guid.Empty).Distinct().ToList();
        var cities = cityIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _context.Cities
                .AsNoTracking()
                .Where(c => cityIds.Contains(c.Id))
                .Select(c => new { c.Id, c.Name })
                .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        string? myCity = null;
        string? partnerCity = null;
        foreach (var p in profiles)
        {
            if (p.CityId == Guid.Empty || !cities.TryGetValue(p.CityId, out var city)) continue;
            if (p.UserId == currentUserId) myCity = city;
            if (p.UserId == partnerUserId) partnerCity = city;
        }

        var interestRows = await _context.UserInterests
            .AsNoTracking()
            .Where(ui => ids.Contains(ui.User.Id))
            .OrderBy(ui => ui.User.Id)
            .ThenBy(ui => ui.Order)
            .Select(ui => new { UserId = ui.User.Id, ui.Interest.Name })
            .ToListAsync(ct);

        var myInterests = interestRows.Where(i => i.UserId == currentUserId).Select(i => i.Name.Trim()).ToList();
        var partnerInterests = interestRows.Where(i => i.UserId == partnerUserId).Select(i => i.Name.Trim()).ToList();
        var uniqueInterests = interestRows.Select(i => i.Name.Trim())
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var mySet = new HashSet<string>(myInterests, StringComparer.OrdinalIgnoreCase);
        var commonInterests = partnerInterests
            .Where(i => mySet.Contains(i))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(i => i, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Порядок вариантов зависит только от пары, а не от того, кто из двоих открыл маршрут.
        var seed = PairSeed(currentUserId, partnerUserId);
        var primaryInterest = commonInterests.Count > 0
            ? commonInterests[seed % commonInterests.Count]
            : uniqueInterests.Count > 0
                ? uniqueInterests[seed % uniqueInterests.Count]
                : null;

        var secondaryInterest = uniqueInterests
            .FirstOrDefault(i => !SameText(i, primaryInterest));

        var topicOptions = new List<MeetingRouteOptionDto>();
        if (primaryInterest != null)
        {
            var kind = commonInterests.Contains(primaryInterest, StringComparer.OrdinalIgnoreCase)
                ? "interestCommon" : "interestAnother";
            var row = options.FirstOrDefault(o => o.Step == "topic" && o.Kind == kind);
            if (row != null)
                topicOptions.Add(ToDto(row, ("interest", primaryInterest)));
        }
        else
        {
            var fallback = options.FirstOrDefault(o => o.Step == "topic" && o.Code == "topic:fallback");
            if (fallback != null) topicOptions.Add(ToDto(fallback));
        }

        if (secondaryInterest != null)
        {
            var row = options.FirstOrDefault(o => o.Step == "topic" && o.Kind == "interestAnother");
            if (row != null) topicOptions.Add(ToDto(row, ("interest", secondaryInterest)));
        }
        else
        {
            var fallback2 = options.FirstOrDefault(o => o.Step == "topic" && o.Code == "topic:fallback2");
            if (fallback2 != null) topicOptions.Add(ToDto(fallback2));
        }

        var freeTopic = options.FirstOrDefault(o => o.Step == "topic" && o.Kind == "free" && o.Code == "topic:free");
        if (freeTopic != null) topicOptions.Add(ToDto(freeTopic));
        topicOptions = DistinctOptions(topicOptions);

        var profileQuestions = await _context.UserQuestions
            .AsNoTracking()
            .Where(q => ids.Contains(q.User.Id) && q.Question != null && q.Question != "")
            .OrderBy(q => q.User.Id)
            .ThenBy(q => q.Order)
            .Select(q => q.Question!)
            .ToListAsync(ct);

        var questionOptions = new List<MeetingRouteOptionDto>();
        var profileQuestionRow = options.FirstOrDefault(o => o.Step == "question" && o.Kind == "profileQuestion");
        if (profileQuestions.Count > 0 && profileQuestionRow != null)
        {
            questionOptions.Add(ToDto(profileQuestionRow, ("question", profileQuestions[seed % profileQuestions.Count])));
        }

        var topicForQuestion = topicOptions[0].Title;
        var interestQuestionRow = options.FirstOrDefault(o => o.Step == "question" && o.Kind == "interestQuestion");
        if (interestQuestionRow != null)
        {
            questionOptions.Add(ToDto(interestQuestionRow, ("topic", topicForQuestion)));
        }

        var lightRows = options.Where(o => o.Step == "question" && o.Kind == "light").ToList();
        if (lightRows.Count > 0)
        {
            var start = seed % lightRows.Count;
            for (var i = 0; i < lightRows.Count && questionOptions.Count < 3; i++)
            {
                var row = lightRows[(start + i) % lightRows.Count];
                questionOptions.Add(ToDto(row));
            }
        }
        questionOptions = DistinctOptions(questionOptions).Take(3).ToList();

        var sameCity = !string.IsNullOrWhiteSpace(myCity)
            && !string.IsNullOrWhiteSpace(partnerCity)
            && SameText(myCity, partnerCity);
        var cityForPlaces = myCity ?? partnerCity;

        string SubtitleForCity(MeetingRouteOption option) =>
            sameCity && !string.IsNullOrWhiteSpace(option.CitySubtitle) && !string.IsNullOrWhiteSpace(cityForPlaces)
                ? CleanText(Format(option.CitySubtitle, ("city", cityForPlaces)), 200)
                : CleanText(Format(option.Subtitle, ("city", cityForPlaces ?? string.Empty)), 200);

        var placeOptions = new List<MeetingRouteOptionDto>();
        var cityPlaceRows = options.Where(o => o.Step == "place" && o.Kind == "cityPlace").ToList();
        foreach (var row in cityPlaceRows)
        {
            placeOptions.Add(new MeetingRouteOptionDto
            {
                Id = row.Code,
                Title = row.Title,
                Subtitle = SubtitleForCity(row)
            });
        }

        var interestPlaceRows = options.Where(o => o.Step == "place" && o.Kind == "interestPlace").ToList();
        var matchedPlace = interestPlaceRows.FirstOrDefault(row =>
            !string.IsNullOrWhiteSpace(row.InterestKeywords) &&
            row.InterestKeywords.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(k => topicForQuestion.Contains(k, StringComparison.OrdinalIgnoreCase)));
        matchedPlace ??= options.FirstOrDefault(o => o.Step == "place" && o.Kind == "interestPlaceDefault");
        if (matchedPlace != null)
        {
            placeOptions.Add(new MeetingRouteOptionDto
            {
                Id = matchedPlace.Code,
                Title = matchedPlace.Title,
                Subtitle = SubtitleForCity(matchedPlace)
            });
        }

        var cityHint = sameCity
            ? Format(Text("hint:same-city"), ("city", cityForPlaces ?? string.Empty))
            : !string.IsNullOrWhiteSpace(myCity) && !string.IsNullOrWhiteSpace(partnerCity)
                ? Format(Text("hint:two-cities"), ("first", myCity), ("second", partnerCity))
                : cityForPlaces != null
                    ? Format(Text("hint:one-city"), ("city", cityForPlaces))
                    : Text("hint:no-city");

        var personalNote = commonInterests.Count > 0
            ? Format(Text("note:common"), ("interest", commonInterests[0]))
            : Text("note:generic");

        var pair = OrderPair(currentUserId, partnerUserId);
        var choices = await _context.MeetingRouteChoices
            .AsNoTracking()
            .Where(c => c.PairLeft == pair.Left && c.PairRight == pair.Right)
            .ToListAsync(ct);

        var route = new MeetingRouteDto
        {
            PartnerName = partnerName,
            CityHint = cityHint,
            PersonalNote = personalNote,
            Steps =
            [
                new MeetingRouteStepDto
                {
                    Key = "topic",
                    Title = Text("step:topic:title"),
                    Subtitle = Text("step:topic:subtitle"),
                    Icon = "auto_awesome",
                    Options = topicOptions
                },
                new MeetingRouteStepDto
                {
                    Key = "question",
                    Title = Text("step:question:title"),
                    Subtitle = Text("step:question:subtitle"),
                    Icon = "mode_comment",
                    Options = questionOptions
                },
                new MeetingRouteStepDto
                {
                    Key = "place",
                    Title = Text("step:place:title"),
                    Subtitle = Text("step:place:subtitle"),
                    Icon = "place",
                    Options = placeOptions
                }
            ]
        };

        return ApplyState(route, choices, currentUserId, partnerUserId);
    }

    private static List<MeetingRouteOptionDto> DistinctOptions(List<MeetingRouteOptionDto> options)
    {
        var result = new List<MeetingRouteOptionDto>();
        foreach (var option in options)
        {
            if (!result.Any(o => SameText(o.Title, option.Title)))
                result.Add(option);
        }
        return result;
    }

    private static MeetingRouteDto ApplyState(
        MeetingRouteDto route,
        List<MeetingRouteChoice> choices,
        Guid currentUserId,
        Guid partnerUserId)
    {
        route.MyChoices = new Dictionary<string, string>(StringComparer.Ordinal);
        route.PartnerChoices = new Dictionary<string, string?>(StringComparer.Ordinal);
        route.PartnerAnswered = new Dictionary<string, bool>(StringComparer.Ordinal);
        route.Revealed = new Dictionary<string, bool>(StringComparer.Ordinal);
        route.PlacesMatched = false;

        var currentUserComplete = route.Steps.All(step =>
            choices.Any(choice => choice.UserId == currentUserId && choice.Step == step.Key));
        var partnerUserComplete = route.Steps.All(step =>
            choices.Any(choice => choice.UserId == partnerUserId && choice.Step == step.Key));
        var bothComplete = currentUserComplete && partnerUserComplete;

        foreach (var step in route.Steps)
        {
            var myChoice = choices.FirstOrDefault(c => c.UserId == currentUserId && c.Step == step.Key)?.OptionId;
            var partnerChoice = choices.FirstOrDefault(c => c.UserId == partnerUserId && c.Step == step.Key)?.OptionId;

            if (myChoice != null) route.MyChoices[step.Key] = myChoice;

            // Все ответы открываются одновременно, когда обе стороны заполнили карточку.
            var revealed = bothComplete;

            route.Revealed[step.Key] = revealed;
            route.PartnerAnswered[step.Key] = partnerChoice != null;
            route.PartnerChoices[step.Key] = revealed ? partnerChoice : null;
            if (step.Key == "place" && revealed &&
                string.Equals(myChoice, partnerChoice, StringComparison.Ordinal))
                route.PlacesMatched = true;
        }

        return route;
    }

    private static (Guid Left, Guid Right) OrderPair(Guid a, Guid b) =>
        string.CompareOrdinal(a.ToString("N"), b.ToString("N")) <= 0 ? (a, b) : (b, a);

    private static int PairSeed(Guid a, Guid b)
    {
        var pair = OrderPair(a, b);
        var bytes = pair.Left.ToByteArray();
        var right = pair.Right.ToByteArray();
        for (var i = 0; i < bytes.Length; i++) bytes[i] ^= right[i];
        return (int)(BitConverter.ToUInt32(bytes, 0) % int.MaxValue);
    }

    private static bool SameText(string? a, string? b) =>
        string.Equals((a ?? string.Empty).Trim(), (b ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);

    private static string CleanText(string text, int maxLength)
    {
        var clean = text.Trim();
        return clean.Length > maxLength ? clean[..maxLength].TrimEnd() + "…" : clean;
    }
}

public sealed class MeetingRouteDto
{
    public string PartnerName { get; set; } = string.Empty;
    public string CityHint { get; set; } = string.Empty;
    public string PersonalNote { get; set; } = string.Empty;
    public List<MeetingRouteStepDto> Steps { get; set; } = [];
    public Dictionary<string, string> MyChoices { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string?> PartnerChoices { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, bool> PartnerAnswered { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, bool> Revealed { get; set; } = new(StringComparer.Ordinal);
    public bool PlacesMatched { get; set; }
}

public sealed class MeetingRouteStepDto
{
    public string Key { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string Icon { get; set; } = string.Empty;
    public List<MeetingRouteOptionDto> Options { get; set; } = [];
}

public sealed class MeetingRouteOptionDto
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
}

public sealed class MeetingRouteChoiceRequest
{
    public string Step { get; set; } = string.Empty;
    public string OptionId { get; set; } = string.Empty;
}
