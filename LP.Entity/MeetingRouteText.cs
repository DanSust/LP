using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace LP.Entity;

/// <summary>
/// Тексты шагов и подсказок «Маршрута к встрече» (с плейсхолдерами).
/// </summary>
[PrimaryKey(nameof(Code))]
public class MeetingRouteText
{
    [StringLength(64)]
    public string Code { get; set; } = string.Empty;

    [StringLength(300)]
    public string Value { get; set; } = string.Empty;
}
