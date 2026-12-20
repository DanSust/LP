// LP.Entity/Store/UserStore.cs
using LP.Common;
using LP.Entity.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Text;

namespace LP.Entity.Store;

public sealed class UserStore : IUserStore
{
    private readonly ApplicationContext _db;
    private readonly ILogger<UserStore> _logger;

    public UserStore(ApplicationContext db, ILogger<UserStore> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<User> GetOrCreateAsync(UserClaims claims, string provider)
    {
        var email = string.IsNullOrWhiteSpace(claims.Email) ? null : claims.Email.Trim();

        _logger.LogWarning(
            "[OAUTH-DIAG] GetOrCreate start: provider={Provider}, providerIdLen={ProviderIdLen}, hasEmail={HasEmail}, emailLen={EmailLen}, username={Username}",
            provider, claims.ProviderId?.Length ?? 0, email is not null, email?.Length ?? 0, claims.Username);

        // 1. Ищем по Provider + ProviderId
        var user = await _db.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Provider == provider &&
                                      u.ProviderId == claims.ProviderId);

        if (user is not null)
        {
            _logger.LogWarning("[OAUTH-DIAG] branch=existing-by-provider userId={UserId}", user.Id);
            _logger.LogInformation("Existing user found: {UserId} via {Provider}",
                user.Id, provider);

            // Обновляем данные
            user.LastLogin = DateTime.UtcNow;

            if (email is not null)
                user.Email = email;

            if (!string.IsNullOrEmpty(claims.FullName))
                user.Caption = claims.FullName;

            await EnsureSocialEmailConfirmedAsync(user.Id);
            await _db.SaveChangesAsync();
            _logger.LogWarning("[OAUTH-DIAG] saved existing user userId={UserId}", user.Id);
            return user;
        }

        // 2. Проверяем email для связывания аккаунтов
        if (email is not null)
        {
            var existingByEmail = await _db.Users
                .FirstOrDefaultAsync(u => u.Email == email);

            if (existingByEmail is not null)
            {
                _logger.LogWarning("[OAUTH-DIAG] branch=link-by-email userId={UserId}", existingByEmail.Id);
                _logger.LogInformation("Linking {Provider} to existing user {UserId}",
                    provider, existingByEmail.Id);

                existingByEmail.Provider = provider;
                existingByEmail.ProviderId = claims.ProviderId;
                existingByEmail.LastLogin = DateTime.UtcNow;

                await EnsureSocialEmailConfirmedAsync(existingByEmail.Id);
                await _db.SaveChangesAsync();
                _logger.LogWarning("[OAUTH-DIAG] saved linked user userId={UserId}", existingByEmail.Id);
                return existingByEmail;
            }
        }

        // 3. Создаем нового пользователя
        _logger.LogWarning("[OAUTH-DIAG] branch=new-user");
        var username = await GenerateUsernameAsync(claims, provider);
        _logger.LogWarning("[OAUTH-DIAG] generated username={Username}", username);
        var caption = !string.IsNullOrEmpty(claims.FullName)
            ? claims.FullName
            : $"{claims.FirstName} {claims.LastName}".Trim();

        user = new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            Username = username,
            Caption = string.IsNullOrEmpty(caption) ? "Пользователь" : caption,
            Provider = provider,
            ProviderId = claims.ProviderId,
            Created = DateTime.UtcNow,
            LastLogin = DateTime.UtcNow
        };

        _db.Users.Add(user);

        // Создаем профиль
        var profile = new Profile
        {
            UserId = user.Id,
            //AvatarUrl = claims.AvatarUrl
        };
        _db.Profiles.Add(profile);

        await EnsureSocialEmailConfirmedAsync(user.Id);
        await _db.SaveChangesAsync();

        _logger.LogWarning("[OAUTH-DIAG] saved new user userId={UserId}", user.Id);
        _logger.LogInformation("Created new user: {UserId} via {Provider}",
            user.Id, provider);

        return user;
    }

    public async Task<User?> GetByIdAsync(Guid id)
    {
        return await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == id);
    }

    public async Task<User?> GetByProviderAsync(string provider, string providerId)
    {
        return await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Provider == provider &&
                                      u.ProviderId == providerId);
    }

    public async Task<User?> GetByEmailAsync(string email)
    {
        if (string.IsNullOrEmpty(email))
            return null;

        return await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Email == email);
    }

    public async Task UpdateLastLoginAsync(Guid userId)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user is not null)
        {
            user.LastLogin = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }
    }

    public async Task<bool> ExistsByEmailAsync(string email)
    {
        if (string.IsNullOrEmpty(email))
            return false;

        return await _db.Users.AnyAsync(u => u.Email == email);
    }

    #region Helpers

    // GetOrCreateAsync используется только OAuth-провайдерами: VK, Telegram, Google.
    // Такие пользователи считаются подтверждёнными без отдельного email-кода.
    private async Task EnsureSocialEmailConfirmedAsync(Guid userId)
    {
        var confirmation = await _db.EmailConfirmations
            .FirstOrDefaultAsync(ec => ec.UserId == userId);

        _logger.LogWarning("[OAUTH-DIAG] email confirmation userId={UserId}, exists={Exists}", userId, confirmation is not null);
        if (confirmation is null)
        {
            _db.EmailConfirmations.Add(new EmailConfirmation
            {
                UserId = userId,
                IsConfirmed = true,
                CreatedAt = DateTime.UtcNow
            });
            return;
        }

        confirmation.IsConfirmed = true;
        confirmation.ConfirmationToken = null;
        confirmation.TokenExpires = null;
    }

    private async Task<string> GenerateUsernameAsync(UserClaims claims, string provider)
    {
        // Пробуем username от провайдера
        if (!string.IsNullOrEmpty(claims.Username))
        {
            var baseName = claims.Username.ToLowerInvariant();
            if (!await UsernameExistsAsync(baseName))
                return baseName;

            // Добавляем суффикс если занято
            for (int i = 1; i <= 1000; i++)
            {
                var candidate = $"{baseName}{i}";
                if (!await UsernameExistsAsync(candidate))
                    return candidate;
            }
        }

        // На основе имени
        if (!string.IsNullOrEmpty(claims.FirstName))
        {
            var transliterated = Transliterate(
                $"{claims.FirstName}_{claims.LastName}".Trim('_').ToLowerInvariant());

            if (string.IsNullOrEmpty(transliterated))
                transliterated = $"user_{Guid.NewGuid():N}[..8]";

            if (!await UsernameExistsAsync(transliterated))
                return transliterated;

            return $"{transliterated}_{Guid.NewGuid():N}[..4]";
        }

        // Fallback
        return $"{provider}_{claims.ProviderId}";
    }

    private async Task<bool> UsernameExistsAsync(string username)
    {
        return await _db.Users.AsNoTracking().AnyAsync(u => u.Username == username);
    }

    private static string Transliterate(string input)
    {
        var map = new Dictionary<char, string>
        {
            ['а'] = "a",
            ['б'] = "b",
            ['в'] = "v",
            ['г'] = "g",
            ['д'] = "d",
            ['е'] = "e",
            ['ё'] = "yo",
            ['ж'] = "zh",
            ['з'] = "z",
            ['и'] = "i",
            ['й'] = "y",
            ['к'] = "k",
            ['л'] = "l",
            ['м'] = "m",
            ['н'] = "n",
            ['о'] = "o",
            ['п'] = "p",
            ['р'] = "r",
            ['с'] = "s",
            ['т'] = "t",
            ['у'] = "u",
            ['ф'] = "f",
            ['х'] = "h",
            ['ц'] = "ts",
            ['ч'] = "ch",
            ['ш'] = "sh",
            ['щ'] = "sch",
            ['ъ'] = "",
            ['ы'] = "y",
            ['ь'] = "",
            ['э'] = "e",
            ['ю'] = "yu",
            ['я'] = "ya",
            [' '] = "_"
        };

        var sb = new StringBuilder();
        foreach (var c in input.ToLowerInvariant())
        {
            if (map.TryGetValue(c, out var replacement))
                sb.Append(replacement);
            else if (char.IsLetterOrDigit(c) || c == '_')
                sb.Append(c);
        }

        return sb.ToString();
    }

    #endregion
}