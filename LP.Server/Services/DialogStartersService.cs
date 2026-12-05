using LP.Entity;
using Microsoft.EntityFrameworkCore;

namespace LP.Server.Services;

public interface IDialogStartersService
{
    Task<DialogStartersResponse> GetForUserAsync(Guid currentUserId, Guid targetUserId, CancellationToken ct = default);
}

public sealed class DialogStartersService : IDialogStartersService
{
    private readonly ApplicationContext _context;
    private readonly LocalAIService _aiService;

    public DialogStartersService(ApplicationContext context, LocalAIService aiService)
    {
        _context = context;
        _aiService = aiService;
    }

    public async Task<DialogStartersResponse> GetForUserAsync(Guid currentUserId, Guid targetUserId, CancellationToken ct = default)
    {
        if (targetUserId == Guid.Empty || targetUserId == currentUserId)
        {
            return new DialogStartersResponse { Starters = Fallback(null) };
        }

        var users = await _context.Users
            .AsNoTracking()
            .Where(u => u.Id == targetUserId || u.Id == currentUserId)
            .Select(u => new { u.Id, u.Caption, u.IsPaused, u.Sex, u.Birthday })
            .ToListAsync(ct);

        var target = users.FirstOrDefault(u => u.Id == targetUserId);
        var current = users.FirstOrDefault(u => u.Id == currentUserId);

        if (target == null || target.IsPaused)
        {
            return new DialogStartersResponse { Starters = Fallback(null) };
        }

        var isBlocked = await _context.IsBlockedEitherWayAsync(currentUserId, targetUserId);
        if (isBlocked)
        {
            return new DialogStartersResponse { Starters = [] };
        }

        var targetProfile = await _context.Profiles
            .AsNoTracking()
            .Where(p => p.UserId == targetUserId)
            .Select(p => new { p.Description, p.Aim })
            .FirstOrDefaultAsync(ct);

        var targetInterests = await _context.UserInterests
            .AsNoTracking()
            .Where(ui => ui.User.Id == targetUserId)
            .OrderBy(ui => ui.Order)
            .Select(ui => ui.Interest.Name)
            .Take(10)
            .ToListAsync(ct);

        var currentInterests = await _context.UserInterests
            .AsNoTracking()
            .Where(ui => ui.User.Id == currentUserId)
            .OrderBy(ui => ui.Order)
            .Select(ui => ui.Interest.Name)
            .Take(20)
            .ToListAsync(ct);

        var targetQuestion = await _context.UserQuestions
            .AsNoTracking()
            .Where(q => q.User.Id == targetUserId && q.Question != null && q.Question != "")
            .OrderBy(q => q.Order)
            .Select(q => q.Question)
            .FirstOrDefaultAsync(ct);

        var name = NormalizeName(target.Caption);
        var commonInterest = FindCommonInterest(currentInterests, targetInterests);
        var topInterest = targetInterests.FirstOrDefault();
        var descriptionTopic = ExtractDescriptionTopic(targetProfile?.Description);
        var speaker = GenderVerb(current?.Sex);
        var targetGender = GenderVerb(target.Sex);

        var standard = BuildStandardStarters(name, commonInterest, topInterest, targetQuestion, descriptionTopic, targetProfile?.Aim, speaker, targetGender);

        if (_aiService.IsEnabled)
        {
            var aiStarters = await TryBuildAiStartersAsync(
                name, current?.Sex, target.Sex, target.Birthday, targetProfile?.Aim,
                targetProfile?.Description, targetInterests, currentInterests, targetQuestion, ct);

            if (aiStarters.Count > 0)
            {
                return new DialogStartersResponse { Starters = aiStarters };
            }
        }

        return new DialogStartersResponse { Starters = standard };
    }

    private async Task<List<DialogStarterDto>> TryBuildAiStartersAsync(
        string? targetName,
        bool? currentSex,
        bool? targetSex,
        DateOnly targetBirthday,
        Aim? aim,
        string? description,
        IReadOnlyList<string> targetInterests,
        IReadOnlyList<string> currentInterests,
        string? targetQuestion,
        CancellationToken ct)
    {
        var profileText = BuildProfileText(targetName, currentSex, targetSex, targetBirthday, aim, description, targetInterests, currentInterests, targetQuestion);
        var aiTexts = await _aiService.GenerateDialogStartersAsync(profileText, ct);

        var starters = aiTexts
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select((text, index) => new DialogStarterDto
            {
                Id = $"ai-{index + 1}",
                Hint = index switch
                {
                    0 => "По анкете",
                    1 => "По интересам",
                    _ => "Лёгкий старт"
                },
                Text = CleanStarterText(text)
            })
            .Where(s => !string.IsNullOrWhiteSpace(s.Text))
            .Take(3)
            .ToList();

        return starters;
    }

    private static string BuildProfileText(
        string? targetName,
        bool? currentSex,
        bool? targetSex,
        DateOnly targetBirthday,
        Aim? aim,
        string? description,
        IReadOnlyList<string> targetInterests,
        IReadOnlyList<string> currentInterests,
        string? targetQuestion)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Имя собеседника: {targetName ?? "не указано"}");
        sb.AppendLine($"Пол собеседника: {SexLabel(targetSex)}");
        sb.AppendLine($"Пол текущего пользователя: {SexLabel(currentSex)}");

        if (targetBirthday != default)
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var age = today.Year - targetBirthday.Year;
            if (targetBirthday > today.AddYears(-age)) age--;
            sb.AppendLine($"Возраст собеседника: {age}");
        }

        sb.AppendLine($"Цель знакомства: {AimLabel(aim)}");

        if (targetInterests.Count > 0)
            sb.AppendLine("Интересы собеседника: " + string.Join(", ", targetInterests.Take(10)));

        if (currentInterests.Count > 0)
            sb.AppendLine("Интересы текущего пользователя: " + string.Join(", ", currentInterests.Take(10)));

        var common = FindCommonInterest(currentInterests, targetInterests);
        if (!string.IsNullOrWhiteSpace(common))
            sb.AppendLine("Общий интерес: " + common);

        if (!string.IsNullOrWhiteSpace(targetQuestion))
            sb.AppendLine("Вопрос из анкеты собеседника: " + CleanQuestion(targetQuestion));

        if (!string.IsNullOrWhiteSpace(description))
        {
            var safeDescription = description.Trim();
            if (safeDescription.Length > 500) safeDescription = safeDescription[..500].TrimEnd() + "…";
            sb.AppendLine("О себе (анкета собеседника): " + safeDescription);
        }

        return sb.ToString();
    }

    private static List<DialogStarterDto> BuildStandardStarters(
        string? name,
        string? commonInterest,
        string? topInterest,
        string? targetQuestion,
        string? descriptionTopic,
        Aim? aim,
        GenderForms speaker,
        GenderForms targetGender)
    {
        var starters = new List<DialogStarterDto>();

        if (!string.IsNullOrWhiteSpace(commonInterest))
        {
            starters.Add(new DialogStarterDto
            {
                Id = "common-interest",
                Hint = "Общий интерес",
                Text = $"Привет{(name == null ? "" : $", {name}")}! Вижу, нам обоим нравится {commonInterest}. Что тебя в этом больше всего цепляет?"
            });
        }

        if (!string.IsNullOrWhiteSpace(targetQuestion))
        {
            starters.Add(new DialogStarterDto
            {
                Id = "question",
                Hint = "Вопрос из анкеты",
                Text = $"{speaker.Saw} у тебя в анкете вопрос: \"{CleanQuestion(targetQuestion!)}\". Интересно, какой у тебя ответ?"
            });
        }

        if (!string.IsNullOrWhiteSpace(topInterest) && !SameText(topInterest, commonInterest))
        {
            starters.Add(new DialogStarterDto
            {
                Id = "interest",
                Hint = "По интересам",
                Text = $"Привет{(name == null ? "" : $", {name}")}! {speaker.Noticed}, что тебе интересно \"{topInterest}\". Как ты к этому {targetGender.Came}?"
            });
        }

        if (!string.IsNullOrWhiteSpace(descriptionTopic))
        {
            starters.Add(new DialogStarterDto
            {
                Id = "about",
                Hint = "По профилю",
                Text = $"Привет! {speaker.Saw} в профиле про \"{descriptionTopic}\". Расскажешь немного подробнее?"
            });
        }

        starters.Add(new DialogStarterDto
        {
            Id = "aim",
            Hint = "Про знакомство",
            Text = BuildAimStarter(aim)
        });

        starters.Add(new DialogStarterDto
        {
            Id = "light",
            Hint = "Лёгкий старт",
            Text = $"Привет{(name == null ? "" : $", {name}")}! Как проходит твой день?"
        });

        var unique = starters
            .Where(s => !string.IsNullOrWhiteSpace(s.Text))
            .GroupBy(s => NormalizeForCompare(s.Text))
            .Select(g => g.First())
            .Take(3)
            .ToList();

        return unique.Count > 0 ? unique : Fallback(name);
    }

    private static List<DialogStarterDto> Fallback(string? name)
    {
        var namePart = name == null ? "" : $", {name}";
        return
        [
            new DialogStarterDto
            {
                Id = "interest",
                Hint = "Лёгкий старт",
                Text = $"Привет{namePart}! Чем ты любишь заниматься в свободное время?"
            },
            new DialogStarterDto
            {
                Id = "profile",
                Hint = "Про знакомство",
                Text = "Что для тебя важно в знакомстве здесь?"
            },
            new DialogStarterDto
            {
                Id = "mood",
                Hint = "Простой вопрос",
                Text = "Как проходит твой день сегодня?"
            }
        ];
    }

    private static string BuildAimStarter(Aim? aim)
    {
        return aim switch
        {
            Aim.aimSerios => "Привет! Что для тебя самое важное в человеке при серьёзном знакомстве?",
            Aim.aimFree => "Привет! Как ты любишь проводить время и с каким настроением знакомишься здесь?",
            _ => "Привет! Что для тебя важно в знакомстве здесь?"
        };
    }

    private static string? FindCommonInterest(IReadOnlyList<string> current, IReadOnlyList<string> target)
    {
        if (current.Count == 0 || target.Count == 0) return null;

        var currentSet = new HashSet<string>(current.Select(NormalizeForCompare), StringComparer.Ordinal);
        return target.FirstOrDefault(i => currentSet.Contains(NormalizeForCompare(i)));
    }

    private static string? ExtractDescriptionTopic(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return null;

        var text = description.Trim();
        var separators = new[] { '.', '!', '?', '\n', '\r', ';' };
        var first = text.Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();

        if (string.IsNullOrWhiteSpace(first)) return null;
        if (first.Length < 6 || first.Length > 60) return null;

        var lower = first.ToLowerInvariant();
        if (lower.Contains("http") || lower.Contains("@") || lower.Contains("t.me") || lower.Contains("instagram"))
            return null;

        return first.TrimEnd('.', '!', '?', ' ', ',');
    }

    private static string CleanQuestion(string question)
    {
        var q = question.Trim();
        if (q.Length > 120) q = q[..120].TrimEnd() + "…";
        return q;
    }

    private static string CleanStarterText(string text)
    {
        var t = text.Trim().Trim('"', '\'', '«', '»');
        if (t.Length > 280) t = t[..280].TrimEnd() + "…";
        return t;
    }

    private static string? NormalizeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var trimmed = name.Trim();
        if (trimmed.Length > 40) trimmed = trimmed[..40].TrimEnd();
        return trimmed.Length == 0 ? null : trimmed;
    }

    private static bool SameText(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        return NormalizeForCompare(a) == NormalizeForCompare(b);
    }

    private static string NormalizeForCompare(string? value)
    {
        return (value ?? string.Empty).Trim().ToLowerInvariant();
    }

    private static GenderForms GenderVerb(bool? sex)
    {
        return sex switch
        {
            true => new GenderForms("Заметила", "Увидела", "пришла"),
            false => new GenderForms("Заметил", "Увидел", "пришёл"),
            _ => new GenderForms("Заметил(а)", "Увидел(а)", "пришёл(ла)")
        };
    }

    private static string SexLabel(bool? sex) => sex switch
    {
        true => "женщина",
        false => "мужчина",
        _ => "не указан"
    };

    private static string AimLabel(Aim? aim) => aim switch
    {
        Aim.aimSerios => "серьёзные отношения",
        Aim.aimFree => "общение без обязательств",
        Aim.aimLater => "пока присматривается",
        _ => "не указано"
    };

    private sealed record GenderForms(string Noticed, string Saw, string Came);
}

public sealed class DialogStartersResponse
{
    public List<DialogStarterDto> Starters { get; set; } = [];
}

public sealed class DialogStarterDto
{
    public string Id { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public string? Hint { get; set; }
}
