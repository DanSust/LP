using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace LP.Entity;

/// <summary>
/// Выбор участника пары на одном из шагов «Маршрута к встрече».
/// PairLeft/PairRight — упорядоченная пара пользователей, чтобы оба видели один и тот же маршрут.
/// </summary>
[PrimaryKey(nameof(PairLeft), nameof(PairRight), nameof(UserId), nameof(Step))]
public class MeetingRouteChoice
{
    public Guid PairLeft { get; set; }
    public Guid PairRight { get; set; }
    public Guid UserId { get; set; }

    [StringLength(16)]
    public string Step { get; set; } = string.Empty;

    [StringLength(64)]
    public string OptionId { get; set; } = string.Empty;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
