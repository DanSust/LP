using System.Globalization;
using System.Text.RegularExpressions;

namespace LP.Server.Services;

/// <summary>Интерес пользователя: название и группа для частичного совпадения.</summary>
public sealed record CompatibilityInterest(string Name, int? Group);

/// <summary>
/// Процент совместимости по интересам и тексту «О себе».
/// Ничего не сохраняет и не обращается к БД — только сравнивает уже загруженные данные.
/// </summary>
public static class CompatibilityCalculator
{
    private const double InterestWeight = 0.5;
    private const double DescriptionWeight = 0.2;
    private const double ZodiacWeight = 0.15;
    private const double EasternZodiacWeight = 0.15;
    private const double SameGroupScore = 0.4;

    private static readonly Regex WordRegex = new(
        @"[\p{L}\p{N}]{3,}",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "а", "без", "больше", "будет", "бы", "был", "была", "были", "быть", "вам", "вас",
        "ваш", "ваша", "ваши", "вверх", "все", "всегда", "всё", "вот", "впрочем", "вчера",
        "где", "да", "даже", "для", "до", "друг", "друга", "другие",
        "его", "ее", "её", "ей", "ему", "если", "есть", "ещё", "еще", "ж", "же", "за", "зачем",
        "здесь", "и", "из", "из-за", "или", "им", "иногда", "их", "к", "как", "какая", "какой",
        "когда", "конечно", "кто", "куда", "ли", "лучше", "между", "меня", "мне", "много",
        "может", "можно", "мой", "моя", "мои", "мы", "на", "над", "надо", "наконец", "нас",
        "не", "него", "нее", "ней", "нет", "ни", "нибудь", "никогда", "ним", "них", "ничего",
        "но", "ну", "о", "об", "один", "она", "они", "опять", "от", "очень", "перед", "по",
        "под", "после", "потом", "почему", "при", "про", "раз", "разве", "с", "сам",
        "сама", "себе", "себя", "свой", "своя", "свои", "сегодня", "сейчас", "со", "совсем",
        "так", "таки", "такой", "там", "тебя", "тем", "теперь", "то", "тогда", "того", "тоже",
        "только", "том", "тот", "тут", "ты", "у", "уже", "хорошо", "хоть", "чего", "человек",
        "чем", "через", "что", "чтобы", "чуть", "эти", "этого", "этой", "этом", "этот", "эту",
        "я"
    };

    public static int? Calculate(
        IReadOnlyCollection<CompatibilityInterest> currentInterests,
        IReadOnlyCollection<CompatibilityInterest> targetInterests,
        string? currentDescription,
        string? targetDescription,
        DateOnly? currentBirthday,
        DateOnly? targetBirthday)
    {
        var components = new (double Weight, double? Score)[]
        {
            (InterestWeight, InterestScore(currentInterests, targetInterests)),
            (DescriptionWeight, DescriptionScore(currentDescription, targetDescription)),
            (ZodiacWeight, ZodiacScore(currentBirthday, targetBirthday)),
            (EasternZodiacWeight, EasternZodiacScore(currentBirthday, targetBirthday))
        };

        var available = components.Where(c => c.Score.HasValue).ToList();
        if (available.Count == 0)
        {
            return null;
        }

        var totalWeight = available.Sum(c => c.Weight);
        var score = available.Sum(c => c.Weight * c.Score!.Value) / totalWeight;

        return (int)Math.Round(Math.Clamp(score, 0, 1) * 100);
    }

    private static double? ZodiacScore(DateOnly? current, DateOnly? target)
    {
        if (current is null || target is null)
        {
            return null;
        }

        var left = ZodiacIndex(current.Value);
        var right = ZodiacIndex(target.Value);
        if (left < 0 || right < 0)
        {
            return null;
        }

        if (left == right)
        {
            return 1;
        }

        var leftElement = ZodiacElements[left];
        var rightElement = ZodiacElements[right];

        if (leftElement == rightElement)
        {
            return 0.8;
        }

        // Огонь с воздухом и земля с водой традиционно считаются совместимыми стихиями.
        if (IsComplementary(leftElement, rightElement))
        {
            return 0.7;
        }

        return 0.4;
    }

    private static double? EasternZodiacScore(DateOnly? current, DateOnly? target)
    {
        if (current is null || target is null
            || current.Value == DateOnly.MinValue || target.Value == DateOnly.MinValue)
        {
            return null;
        }

        var left = EasternZodiacIndex(current.Value);
        var right = EasternZodiacIndex(target.Value);
        if (left < 0 || right < 0 || left > 11 || right > 11)
        {
            return null;
        }

        if (left == right)
        {
            return 1;
        }

        if (IsPair(left, right, SixHarmonies))
        {
            return 0.9;
        }

        if (IsSameGroup(left, right, Trines))
        {
            return 0.85;
        }

        if (IsPair(left, right, Clashes))
        {
            return 0.4;
        }

        return 0.6;
    }

    /// <summary>Индекс животного восточного календаря: 0 — Крыса, 11 — Свинья.</summary>
    private static int EasternZodiacIndex(DateOnly date)
    {
        var value = date.ToDateTime(TimeOnly.MinValue);

        // .NET умеет учитывать китайский новый год, который смещает знак в январе–феврале.
        if (value.Year is >= 1901 and <= 2100)
        {
            var calendar = new ChineseLunisolarCalendar();
            // GetTerrestrialBranch возвращает 1..12, внутренний индекс — 0..11.
            return calendar.GetTerrestrialBranch(calendar.GetSexagenaryYear(value)) - 1;
        }

        // Для дат вне диапазона календаря — приближение по году: 1984, 2020 — Крыса.
        return ((date.Year - 4) % 12 + 12) % 12;
    }

    private static bool IsPair(int left, int right, int[][] pairs)
    {
        return pairs.Any(pair =>
            (pair[0] == left && pair[1] == right) ||
            (pair[0] == right && pair[1] == left));
    }

    private static bool IsSameGroup(int left, int right, int[][] groups)
    {
        return groups.Any(group => group.Contains(left) && group.Contains(right));
    }

    private static readonly int[][] SixHarmonies =
    {
        new[] { 0, 1 },   // Крыса — Бык
        new[] { 2, 11 },  // Тигр — Свинья
        new[] { 3, 9 },   // Кролик — Собака
        new[] { 4, 8 },   // Дракон — Петух
        new[] { 5, 7 },   // Змея — Лошадь
        new[] { 6, 10 }   // Коза — Обезьяна
    };

    private static readonly int[][] Trines =
    {
        new[] { 0, 4, 8 },   // Крыса — Дракон — Обезьяна
        new[] { 1, 5, 9 },   // Бык — Змея — Петух
        new[] { 2, 6, 10 },  // Тигр — Лошадь — Собака
        new[] { 3, 7, 11 }   // Кролик — Коза — Свинья
    };

    private static readonly int[][] Clashes =
    {
        new[] { 0, 6 },  // Крыса — Лошадь
        new[] { 1, 7 },  // Бык — Коза
        new[] { 2, 8 },  // Тигр — Обезьяна
        new[] { 3, 9 },  // Кролик — Петух
        new[] { 4, 10 }, // Дракон — Собака
        new[] { 5, 11 }  // Змея — Свинья
    };

    private static bool IsComplementary(ZodiacElement left, ZodiacElement right)
    {
        return (left, right) is
            (ZodiacElement.Fire, ZodiacElement.Air) or
            (ZodiacElement.Air, ZodiacElement.Fire) or
            (ZodiacElement.Earth, ZodiacElement.Water) or
            (ZodiacElement.Water, ZodiacElement.Earth);
    }

    /// <summary>Индекс знака зодиака: 0 — Овен, 11 — Рыбы.</summary>
    private static int ZodiacIndex(DateOnly date)
    {
        if (date == DateOnly.MinValue)
        {
            return -1;
        }

        var day = date.Day;
        return date.Month switch
        {
            1 => day <= 19 ? 11 : 10,
            2 => day <= 18 ? 10 : 11,
            3 => day <= 20 ? 11 : 0,
            4 => day <= 19 ? 0 : 1,
            5 => day <= 20 ? 1 : 2,
            6 => day <= 20 ? 2 : 3,
            7 => day <= 22 ? 3 : 4,
            8 => day <= 22 ? 4 : 5,
            9 => day <= 22 ? 5 : 6,
            10 => day <= 22 ? 6 : 7,
            11 => day <= 21 ? 7 : 8,
            12 => day <= 21 ? 8 : 9,
            _ => -1
        };
    }

    private enum ZodiacElement
    {
        Fire,
        Earth,
        Air,
        Water
    }

    private static readonly ZodiacElement[] ZodiacElements =
    {
        ZodiacElement.Fire,    // Овен
        ZodiacElement.Earth,   // Телец
        ZodiacElement.Air,     // Близнецы
        ZodiacElement.Water,   // Рак
        ZodiacElement.Fire,    // Лев
        ZodiacElement.Earth,   // Дева
        ZodiacElement.Air,     // Весы
        ZodiacElement.Water,   // Скорпион
        ZodiacElement.Fire,    // Стрелец
        ZodiacElement.Earth,   // Козерог
        ZodiacElement.Air,     // Водолей
        ZodiacElement.Water    // Рыбы
    };

    private static double? InterestScore(
        IReadOnlyCollection<CompatibilityInterest> current,
        IReadOnlyCollection<CompatibilityInterest> target)
    {
        var left = NormalizeInterests(current);
        var right = NormalizeInterests(target);

        if (left.Count == 0 && right.Count == 0)
        {
            return null;
        }

        var denominator = Math.Max(left.Count, right.Count);
        if (denominator == 0)
        {
            return null;
        }

        var leftScore = left.Count == 0 ? 0 : MatchScore(left, right) / denominator;
        var rightScore = right.Count == 0 ? 0 : MatchScore(right, left) / denominator;

        return Math.Clamp((leftScore + rightScore) / 2, 0, 1);
    }

    private static List<CompatibilityInterest> NormalizeInterests(
        IReadOnlyCollection<CompatibilityInterest> source)
    {
        return source
            .Select(i => new CompatibilityInterest(Normalize(i.Name), i.Group))
            .Where(i => !string.IsNullOrWhiteSpace(i.Name))
            .ToList();
    }

    private static double MatchScore(
        IReadOnlyCollection<CompatibilityInterest> source,
        IReadOnlyCollection<CompatibilityInterest> target)
    {
        var names = target.Select(i => i.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var groups = target
            .Where(i => i.Group.HasValue)
            .Select(i => i.Group!.Value)
            .ToHashSet();

        var score = 0.0;
        foreach (var interest in source)
        {
            if (names.Contains(interest.Name))
            {
                score += 1;
            }
            else if (interest.Group.HasValue && groups.Contains(interest.Group.Value))
            {
                score += SameGroupScore;
            }
        }

        return score;
    }

    private static double? DescriptionScore(string? current, string? target)
    {
        var left = Tokenize(current);
        var right = Tokenize(target);

        if (left.Count == 0 && right.Count == 0)
        {
            return null;
        }

        if (left.Count == 0 || right.Count == 0)
        {
            return 0;
        }

        var intersection = left.Intersect(right, StringComparer.OrdinalIgnoreCase).Count();
        var union = left.Union(right, StringComparer.OrdinalIgnoreCase).Count();

        return union == 0 ? 0 : Math.Clamp(intersection / (double)union, 0, 1);
    }

    private static HashSet<string> Tokenize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        return WordRegex
            .Matches(text.ToLowerInvariant())
            .Select(m => m.Value)
            .Where(word => !StopWords.Contains(word))
            .Take(80)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static string Normalize(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : Regex.Replace(value.Trim().ToLowerInvariant(), @"\s+", " ");
    }
}
