using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace LP.Entity;

[Index(nameof(ChatId), nameof(ReviewerId), IsUnique = true)]
[Index(nameof(RatedUserId))]
public class ChatReview : BaseEntity
{
    public Guid ChatId { get; set; }
    public Guid ReviewerId { get; set; }
    public Guid RatedUserId { get; set; }
    [Range(1, 5)] public int Rating { get; set; }
    [MaxLength(32)] public string? Tag { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
