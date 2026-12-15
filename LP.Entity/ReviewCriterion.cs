using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace LP.Entity;

[Index(nameof(Code), IsUnique = true)]
public class ReviewCriterion : BaseEntity
{
    [StringLength(64)]
    public string Code { get; set; } = string.Empty;

    [StringLength(200)]
    public string Name { get; set; } = string.Empty;

    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
