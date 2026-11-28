namespace LP.Server.DTO.Profiles;

/// <summary>
/// Публичное представление демо-профиля. Не содержит email, точную дату
/// рождения, дату регистрации, путь к файлу фото и другие приватные поля User.
/// </summary>
public class PublicProfileListItemDto
{
    public Guid Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Age { get; set; }
    public string? City { get; set; }
    public string Summary { get; set; } = string.Empty;
    public Guid? PhotoId { get; set; }
    public string[] Interests { get; set; } = [];
    public bool IsDemo { get; set; }
    public bool AiGenerated { get; set; }
}

public sealed class PublicProfileDetailDto : PublicProfileListItemDto
{
    public string Description { get; set; } = string.Empty;
}
