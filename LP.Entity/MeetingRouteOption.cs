using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace LP.Entity;

/// <summary>
/// Справочник вариантов для шагов «Маршрута к встрече».
/// Тексты могут содержать плейсхолдеры {interest}, {question}, {topic}, {city}.
/// </summary>
[PrimaryKey(nameof(Code))]
public class MeetingRouteOption
{
    [StringLength(64)]
    public string Code { get; set; } = string.Empty;

    [StringLength(16)]
    public string Step { get; set; } = string.Empty;

    [StringLength(32)]
    public string Kind { get; set; } = string.Empty;

    [StringLength(200)]
    public string Title { get; set; } = string.Empty;

    [StringLength(200)]
    public string Subtitle { get; set; } = string.Empty;

    [StringLength(200)]
    public string? CitySubtitle { get; set; }

    [StringLength(200)]
    public string? InterestKeywords { get; set; }

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;
}
