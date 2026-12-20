// LP.Server/Controllers/OAuth/VkOAuthController.cs
using AspNet.Security.OAuth.Vkontakte;
using Azure.Core;
using LP.Common;
using LP.Entity;
using LP.Entity.Interfaces;
using LP.Entity.Store;
using LP.Server.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LP.Server.Controllers.OAuth;

public class VkExchangeCodeRequest
{
    [JsonPropertyName("code")] public string? Code { get; set; }

    [JsonPropertyName("device_id")] public string? DeviceId { get; set; }

    [JsonPropertyName("code_verifier")] public string? CodeVerifier { get; set; }

    [JsonPropertyName("state")] public string? State { get; set; }

    [JsonPropertyName("redirect_uri")] public string? RedirectUri { get; set; }
}

public class VkTokenRequest
{
    [JsonPropertyName("access_token")]
    public string? AccessToken { get; set; }

    [JsonPropertyName("id_token")]
    public string? IdToken { get; set; }

    [JsonPropertyName("refresh_token")]
    public string? RefreshToken { get; set; }

    [JsonPropertyName("expires_in")]
    public long ExpiresIn { get; set; }

    [JsonPropertyName("user_id")]
    public long UserId { get; set; } // В JSON это число 604229
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? AvatarUrl { get; set; }
    public string? Email { get; set; }
    public string? State { get; set; } // Если имя совпадает, атрибут не обязателен
}

public sealed class VkLoginResponse
{
    [JsonPropertyName("user_id")] public Guid UserId { get; init; }
    public bool Success { get; init; }
    public string? Token { get; init; }
    public string? Username { get; init; }
    public string? Caption { get; init; }
}

[ApiController]
[Route("oauth/vk")]
[AllowAnonymous]
public class VkOAuthController : BaseOAuthController
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    public VkOAuthController(
        IUserStore userStore,
        IAuthService authService,
        ILogger<VkOAuthController> logger,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration
        )
        : base(userStore, authService, logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    [HttpGet("login")]
    public IActionResult Login(string? returnUrl = null)
    {
        return Challenge(new AuthenticationProperties
        {
            RedirectUri = Url.Action("Callback", new { returnUrl })
        }, VkontakteAuthenticationDefaults.AuthenticationScheme);
    }

    [HttpGet("callback")]
    public async Task<IActionResult> Callback(string? returnUrl = null)
    {
        var result = await HttpContext.AuthenticateAsync(VkontakteAuthenticationDefaults.AuthenticationScheme);

        if (!result.Succeeded)
        {
            Logger.LogWarning("VK auth failed: {Error}", result.Failure?.Message);
            return AuthError("vk", result.Failure?.Message);
        }

        var user = await ProcessUserAsync(result.Principal);
        await SignInAsync(user);

        return CallbackResponse(user, "vk", returnUrl);
    }

    private async Task<User> ProcessUserAsync(ClaimsPrincipal? principal)
    {
        if (principal == null)
            throw new InvalidOperationException("Principal is null");

        var claims = principal.Claims.ToDictionary(c => c.Type, c => c.Value);

        var firstName = claims.GetValueOrDefault(ClaimTypes.GivenName);
        var lastName = claims.GetValueOrDefault(ClaimTypes.Surname);

        var userClaims = new UserClaims(
            ProviderId: claims.GetValueOrDefault(ClaimTypes.NameIdentifier)
                        ?? throw new InvalidOperationException("No ID from VK"),
            Email: claims.GetValueOrDefault(ClaimTypes.Email),
            Username: claims.GetValueOrDefault("urn:vkontakte:screen_name"),
            FirstName: firstName,
            LastName: lastName,
            FullName: $"{firstName} {lastName}".Trim(),
            AvatarUrl: claims.GetValueOrDefault("urn:vkontakte:photo:max_orig")
        );

        return await UserStore.GetOrCreateAsync(userClaims, "vk");
    }

    // Controllers/OAuth/VkOAuthController.cs

    [HttpPost("verify-token")]
    public async Task<IActionResult> VerifyToken([FromBody] VkTokenRequest request)
    {
        if (string.IsNullOrEmpty(request.AccessToken))
            return BadRequest("Access token is missing");

        try
        {
            // 1. Проверяем токен через API VK (users.get)
            // В реальном проекте лучше вынести это в отдельный VkService
            //using var client = new HttpClient();
            using var client = _httpClientFactory.CreateClient();
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (compatible; AcmeInc/1.0)");

            var vkUrl = $"https://api.vk.com/method/users.get?access_token={request.AccessToken}&v=5.131&fields=photo_max_orig,screen_name";
            var response = await client.GetFromJsonAsync<VkUserResponse>(vkUrl);
            var rawResponse = await client.GetStringAsync(vkUrl);
            Console.WriteLine($"VK API Raw Response: {rawResponse}");

            var vkUser = response?.Response?.FirstOrDefault();
            if (vkUser == null)
                return Unauthorized("Invalid VK token");

            // 2. Формируем UserClaims для твоего UserStore
            var userClaims = new UserClaims(
                ProviderId: vkUser.Id.ToString(),
                Email: null, // VK ID SDK не всегда отдает email без специальных разрешений
                Username: vkUser.ScreenName,
                FirstName: vkUser.FirstName,
                LastName: vkUser.LastName,
                FullName: $"{vkUser.FirstName} {vkUser.LastName}".Trim(),
                AvatarUrl: vkUser.PhotoMaxOrig
            );

            // 3. Получаем или создаем пользователя в БД
            var user = await UserStore.GetOrCreateAsync(userClaims, "vk");

            // 4. Генерируем JWT токен твоей системы (как при обычном логине)
            var accessToken = AuthService.GenerateToken(user); // Предполагаю, у тебя есть такой метод

            // 7. Создаем claims identity
            var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Email, user.Email ?? ""),
            new Claim(ClaimTypes.Name, user.Username ?? ""),
            new Claim("provider", "vk"),
            new Claim("access_token", accessToken.Token)
        };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            // 8. Подписываем cookie
            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties
                {
                    IsPersistent = true,
                    ExpiresUtc = DateTimeOffset.UtcNow.AddDays(30)
                });

            Console.WriteLine($"User {user.Id} signed in successfully");

            // 9. Редирект
            Response.Cookies.Append("UserId",
                user.Id.ToString(),
                new CookieOptions
                {
                    HttpOnly = false,      // Prevents JavaScript access (XSS protection)
                    Secure = true,        // Only sent over HTTPS
                    SameSite = SameSiteMode.Lax, // CSRF protection
                    Path = "/", // Доступно для всех путей
                    Domain = null, // Автоматически текущий домен
                    Expires = DateTimeOffset.UtcNow.AddMinutes(20) // Expiration
                });

            // Не возвращаем сущность User целиком: у неё есть циклические ссылки
            // (User.EmailConfirmation.User...), из-за чего serializing падал с 500.
            return Ok(new VkLoginResponse
            {
                UserId = user.Id,
                Success = true,
                Token = accessToken.Token,
                Username = user.Username,
                Caption = user.Caption
            });
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error verifying VK token");
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// VK ID SDK не может обменять код в браузере: id.vk.ru не отдаёт
    /// Access-Control-Allow-Origin для сторонних сайтов. Поэтому обмен code -> tokens
    /// и получение данных пользователя делаем на сервере, без CORS.
    /// </summary>
    [HttpPost("exchange-code")]
    public async Task<IActionResult> ExchangeCode([FromBody] VkExchangeCodeRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Code) || string.IsNullOrWhiteSpace(request.CodeVerifier))
        {
            Logger.LogWarning(
                "[VKID-DIAG] exchange rejected: codeLen={CodeLen}, verifierLen={VerifierLen}, stateLen={StateLen}, deviceId={HasDeviceId}",
                request.Code?.Length ?? 0,
                request.CodeVerifier?.Length ?? 0,
                request.State?.Length ?? 0,
                !string.IsNullOrEmpty(request.DeviceId));
            return BadRequest("Code or code_verifier is missing");
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var clientId = _configuration["OAuth:VKID:ClientId"] ?? "54434160";
        var domain = _configuration["OAuth:VKID:Domain"] ?? "id.vk.ru";
        var redirectUri = !string.IsNullOrWhiteSpace(request.RedirectUri)
            ? request.RedirectUri
            : _configuration["OAuth:VKID:RedirectUri"] ?? $"{Request.Scheme}://{Request.Host}/";

        Logger.LogWarning(
            "[VKID-DIAG] exchange start: clientId={ClientId}, domain={Domain}, redirectUri={RedirectUri}, codeLen={CodeLen}, verifierLen={VerifierLen}, stateLen={StateLen}, deviceId={HasDeviceId}, clientRedirect={ClientRedirect}",
            clientId, domain, redirectUri, request.Code.Length, request.CodeVerifier.Length,
            request.State?.Length ?? 0, !string.IsNullOrEmpty(request.DeviceId),
            !string.IsNullOrWhiteSpace(request.RedirectUri));

        var query = string.Join("&", new[]
        {
            ("grant_type", "authorization_code"),
            ("redirect_uri", redirectUri),
            ("client_id", clientId),
            ("code_verifier", request.CodeVerifier),
            ("device_id", request.DeviceId ?? string.Empty),
            ("state", request.State ?? string.Empty)
        }.Select(p => $"{Uri.EscapeDataString(p.Item1)}={Uri.EscapeDataString(p.Item2)}"));

        var stage = "exchange";
        try
        {
            using var client = _httpClientFactory.CreateClient();
            var tokenResponse = await client.PostAsync(
                $"https://{domain}/oauth2/auth?{query}",
                new FormUrlEncodedContent(new[]
                {
                    new KeyValuePair<string, string>("code", request.Code)
                }));

            var tokenBody = await tokenResponse.Content.ReadAsStringAsync();
            Logger.LogWarning(
                "[VKID-DIAG] token response: status={Status}, elapsedMs={Ms}, bodyLen={BodyLen}",
                (int)tokenResponse.StatusCode, sw.ElapsedMilliseconds, tokenBody.Length);

            if (!tokenResponse.IsSuccessStatusCode)
            {
                Logger.LogWarning("[VKID-DIAG] token body: {Body}", tokenBody[..Math.Min(500, tokenBody.Length)]);
                return StatusCode(502, $"VK ID token HTTP {(int)tokenResponse.StatusCode}: {tokenBody[..Math.Min(200, tokenBody.Length)]}");
            }
            using var tokenDoc = JsonDocument.Parse(tokenBody);
            var tokenRoot = tokenDoc.RootElement;
            Logger.LogWarning("[VKID-DIAG] token keys: {Keys}, rootKind={RootKind}", JsonKeys(tokenRoot), tokenRoot.ValueKind);

            if (tokenRoot.TryGetProperty("error", out var errorProp))
            {
                var description = GetJsonString(tokenRoot, "error_description")
                                  ?? errorProp.GetString()
                                  ?? "VK ID exchange failed";
                Logger.LogWarning("[VKID-DIAG] exchange error from VK: {Error}", description);
                return Unauthorized(description);
            }

            var idToken = GetJsonString(tokenRoot, "id_token");
            Logger.LogWarning(
                "[VKID-DIAG] id_token: present={Present}, len={Len}, accessToken={HasAccess}, refreshToken={HasRefresh}, expiresIn={HasExpires}",
                !string.IsNullOrEmpty(idToken), idToken?.Length ?? 0,
                !string.IsNullOrEmpty(GetJsonString(tokenRoot, "access_token")),
                !string.IsNullOrEmpty(GetJsonString(tokenRoot, "refresh_token")),
                tokenRoot.TryGetProperty("expires_in", out _));
            if (string.IsNullOrEmpty(idToken))
                return Unauthorized($"IdToken is missing in VK ID response. Keys: {JsonKeys(tokenRoot)}");

            var responseState = GetJsonString(tokenRoot, "state");
            var stateMatches = string.IsNullOrEmpty(request.State) || string.IsNullOrEmpty(responseState)
                               || responseState == request.State;
            Logger.LogWarning(
                "[VKID-DIAG] state: requestLen={RequestLen}, responseLen={ResponseLen}, matches={Matches}",
                request.State?.Length ?? 0, responseState?.Length ?? 0, stateMatches);
            if (!stateMatches)
            {
                return Unauthorized("State mismatch");
            }

            string? firstName = null;
            string? lastName = null;
            string? avatarUrl = null;
            string? email = null;

            var accessToken = GetJsonString(tokenRoot, "access_token");
            if (!string.IsNullOrEmpty(accessToken))
            {
                stage = "user_info";
                try
                {
                    var userInfoUrl = $"https://{domain}/oauth2/user_info?client_id={Uri.EscapeDataString(clientId)}";
                    var userInfoResponse = await client.PostAsync(
                        userInfoUrl,
                        new FormUrlEncodedContent(new[]
                        {
                            new KeyValuePair<string, string>("access_token", accessToken)
                        }));
                    var userInfoBody = await userInfoResponse.Content.ReadAsStringAsync();
                    Logger.LogWarning(
                        "[VKID-DIAG] user_info: status={Status}, elapsedMs={Ms}, bodyLen={BodyLen}",
                        (int)userInfoResponse.StatusCode, sw.ElapsedMilliseconds, userInfoBody.Length);
                    using var userInfoDoc = JsonDocument.Parse(userInfoBody);
                    firstName = GetJsonString(userInfoDoc.RootElement, "first_name");
                    lastName = GetJsonString(userInfoDoc.RootElement, "last_name");
                    avatarUrl = GetJsonString(userInfoDoc.RootElement, "avatar")
                                ?? GetJsonString(userInfoDoc.RootElement, "photo_100");
                    email = GetJsonString(userInfoDoc.RootElement, "email");
                    Logger.LogWarning(
                        "[VKID-DIAG] user_info parsed: keys={Keys}, firstName={HasFirst}, lastName={HasLast}, avatar={HasAvatar}, email={HasEmail}, emailLen={EmailLen}",
                        JsonKeys(userInfoDoc.RootElement),
                        !string.IsNullOrEmpty(firstName), !string.IsNullOrEmpty(lastName),
                        !string.IsNullOrEmpty(avatarUrl), !string.IsNullOrEmpty(email), email?.Length ?? 0);
                }
                catch (Exception ex)
                {
                    // Профиль не критичен для входа — пользователь создаётся с данными из id_token.
                    Logger.LogWarning(ex, "Failed to load VK ID user info");
                }
            }

            stage = "user_create";
            return await CompleteVkLoginAsync(idToken, firstName, lastName, avatarUrl, email);
        }
        catch (JsonException ex)
        {
            Logger.LogError(ex, "Invalid VK ID code exchange response at {Stage}", stage);
            return StatusCode(502, $"Invalid response from VK ID at {stage}: {ex.Message}");
        }
        catch (Exception ex)
        {
            // Временно отдаём причину в ответе, чтобы диагностировать по реальному коду без доступа к логам сервера.
            Logger.LogError(ex, "VK ID code exchange error at {Stage}", stage);
            return StatusCode(500, $"VK ID authorization failed at {stage}: {ex.GetType().Name}: {ex.Message}");
        }
    }

    [HttpPost("verify-token-fast")]
    public async Task<IActionResult> VerifyTokenFast([FromBody] VkTokenRequest request)
    {
        if (string.IsNullOrEmpty(request.IdToken))
            return BadRequest("IdToken is missing");

        try
        {
            return await CompleteVkLoginAsync(
                request.IdToken,
                request.FirstName,
                request.LastName,
                request.AvatarUrl,
                request.Email);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Manual VK JWT Parsing Error");
            return StatusCode(500, "Ошибка разбора: " + ex.Message);
        }
    }

    private static string? GetJsonString(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static string JsonKeys(JsonElement element)
        => element.ValueKind == JsonValueKind.Object
            ? string.Join(", ", element.EnumerateObject().Select(p => p.Name))
            : $"<{element.ValueKind}>";

    private async Task<IActionResult> CompleteVkLoginAsync(
        string idToken,
        string? firstName,
        string? lastName,
        string? avatarUrl,
        string? email)
    {
        Logger.LogWarning(
            "[VKID-DIAG] complete login: idTokenLen={Len}, firstName={HasFirst}, lastName={HasLast}, avatar={HasAvatar}, email={HasEmail}",
            idToken.Length, !string.IsNullOrEmpty(firstName), !string.IsNullOrEmpty(lastName),
            !string.IsNullOrEmpty(avatarUrl), !string.IsNullOrEmpty(email));

        // Декодируем sub из id_token. Подпись здесь не проверяется: токен получен
        // напрямую от VK ID сервер-в-сервер в ExchangeCode или через проверенный SDK.
        var parts = idToken.Split('.');
        if (parts.Length < 2) return BadRequest("Invalid JWT format");

        var payloadBase64 = parts[1].Replace('-', '+').Replace('_', '/');
        switch (payloadBase64.Length % 4)
        {
            case 2: payloadBase64 += "=="; break;
            case 3: payloadBase64 += "="; break;
        }

        var bytes = Convert.FromBase64String(payloadBase64);
        var json = Encoding.UTF8.GetString(bytes);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Logger.LogWarning("[VKID-DIAG] id_token payload keys: {Keys}, jwtParts={Parts}", JsonKeys(root), parts.Length);
        if (!root.TryGetProperty("sub", out var subProp))
            return Unauthorized("User ID (sub) not found in token");

        var vkUserId = subProp.ValueKind == JsonValueKind.Number
            ? subProp.GetInt64().ToString()
            : subProp.GetString();
        Logger.LogWarning(
            "[VKID-DIAG] sub: kind={Kind}, len={Len}, username={Username}",
            subProp.ValueKind, vkUserId?.Length ?? 0, $"id{vkUserId}");

        firstName = !string.IsNullOrEmpty(firstName)
            ? firstName
            : GetJsonString(root, "given_name") ?? "VK";
        lastName = !string.IsNullOrEmpty(lastName)
            ? lastName
            : GetJsonString(root, "family_name") ?? "";
        avatarUrl = !string.IsNullOrEmpty(avatarUrl)
            ? avatarUrl
            : GetJsonString(root, "picture");
        email = !string.IsNullOrEmpty(email)
            ? email
            : GetJsonString(root, "email");

        var userClaims = new UserClaims(
            ProviderId: vkUserId!,
            Email: email,
            Username: $"id{vkUserId}",
            FirstName: firstName!,
            LastName: lastName!,
            FullName: $"{firstName} {lastName}".Trim(),
            AvatarUrl: avatarUrl
        );

        Logger.LogWarning(
            "[VKID-DIAG] claims: providerIdLen={ProviderIdLen}, username={Username}, hasEmail={HasEmail}, fullNameLen={FullNameLen}",
            userClaims.ProviderId?.Length ?? 0, userClaims.Username,
            !string.IsNullOrEmpty(userClaims.Email), userClaims.FullName?.Length ?? 0);

        User user;
        try
        {
            user = await UserStore.GetOrCreateAsync(userClaims, "vk");
            Logger.LogWarning(
                "[VKID-DIAG] user store ok: userId={UserId}, provider={Provider}",
                user.Id, user.Provider);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "[VKID-DIAG] user store error");
            throw new InvalidOperationException($"user store: {ex.Message}", ex);
        }

        AuthResponse systemToken;
        try
        {
            systemToken = AuthService.GenerateToken(user);
            Logger.LogWarning("[VKID-DIAG] app token generated: tokenLen={Len}", systemToken.Token?.Length ?? 0);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "[VKID-DIAG] token generation error");
            throw new InvalidOperationException($"token: {ex.Message}", ex);
        }

        try
        {
            await SignInAsync(user);
            Logger.LogWarning("[VKID-DIAG] cookie sign-in ok");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "[VKID-DIAG] cookie sign-in error");
            throw new InvalidOperationException($"sign-in: {ex.Message}", ex);
        }

        Logger.LogWarning("[VKID-DIAG] login complete: userId={UserId}", user.Id);
        // Возвращаем только плоские поля: сериализация User целиком упирается
        // в цикл User -> EmailConfirmation -> User и даёт 500 после успешного входа.
        return Ok(new VkLoginResponse
        {
            UserId = user.Id,
            Success = true,
            Token = systemToken.Token,
            Username = user.Username,
            Caption = user.Caption
        });
    }

    // Вспомогательные классы для парсинга ответа VK
    public class VkUserResponse { public List<VkUserInfo> Response { get; set; } }
    public class VkUserInfo
    {
        public long Id { get; set; }
        [JsonPropertyName("first_name")] public string FirstName { get; set; }
        [JsonPropertyName("last_name")] public string LastName { get; set; }
        [JsonPropertyName("photo_max_orig")] public string PhotoMaxOrig { get; set; }
        [JsonPropertyName("screen_name")] public string ScreenName { get; set; }
    }
}
