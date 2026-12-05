using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LP.Server.Services
{
    public class ProfileAnalysisResult
    {
        public string Summary { get; set; } = string.Empty;
        public List<string> Strengths { get; set; } = [];
        public List<string> Tips { get; set; } = [];
        public List<string> DialogStarters { get; set; } = [];
    }

    public class DialogStartersAiResult
    {
        public List<string> Starters { get; set; } = [];
    }

    public class LocalAIService
    {
        private readonly HttpClient _httpClient;
        private readonly IConfiguration _config;
        private readonly ILogger<LocalAIService> _logger;

        public LocalAIService(HttpClient httpClient, IConfiguration config, ILogger<LocalAIService> logger)
        {
            _httpClient = httpClient;
            _config = config;
            _logger = logger;
        }

        public bool IsEnabled => _config.GetValue<bool>("AI:Enabled");

        private string BaseUrl =>
            (_config["AI:BaseUrl"] ?? "https://openrouter.ai/api/v1").Trim().TrimEnd('/');

        private string Model =>
            _config["AI:Model"] ?? "meta-llama/llama-3.2-3b-instruct:free";

        private static readonly SemaphoreSlim ModelsLock = new(1, 1);
        private static IReadOnlyList<string> _cachedFreeModels = Array.Empty<string>();
        private static DateTimeOffset _modelsCacheExpiresAt = DateTimeOffset.MinValue;

        private async Task<IReadOnlyList<string>> ModelsToTryAsync(CancellationToken ct)
        {
            var configured = Model?.Trim();
            var discovered = await GetAvailableFreeModelsAsync(ct);

            // Если настроенная модель есть в каталоге — пробуем её первой.
            // Если каталога нет (сеть/ошибка) — всё равно попробуем настроенную и fallback-список.
            var hardcodedFallbacks = new[]
            {
                "meta-llama/llama-3.2-3b-instruct:free",
                "google/gemma-3-4b-it:free",
                "qwen/qwen3-4b:free",
                "deepseek/deepseek-r1-0528:free"
            };

            return new[] { configured }
                .Concat(discovered)
                .Concat(hardcodedFallbacks)
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Select(m => m!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private async Task<IReadOnlyList<string>> GetAvailableFreeModelsAsync(CancellationToken ct)
        {
            if (DateTimeOffset.UtcNow < _modelsCacheExpiresAt && _cachedFreeModels.Count > 0)
            {
                return _cachedFreeModels;
            }

            await ModelsLock.WaitAsync(ct);
            try
            {
                if (DateTimeOffset.UtcNow < _modelsCacheExpiresAt && _cachedFreeModels.Count > 0)
                {
                    return _cachedFreeModels;
                }

                using var request = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}/models");
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                if (!string.IsNullOrWhiteSpace(ApiKey))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
                }

                using var response = await _httpClient.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                {
                    _modelsCacheExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5);
                    return _cachedFreeModels;
                }

                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

                if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                {
                    _modelsCacheExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5);
                    return _cachedFreeModels;
                }

                var models = data.EnumerateArray()
                    .Select(x => x.TryGetProperty("id", out var id) ? id.GetString() : null)
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .Select(id => id!.Trim())
                    .Where(IsUsableFreeModel)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(20)
                    .ToList();

                _cachedFreeModels = models;
                _modelsCacheExpiresAt = DateTimeOffset.UtcNow.AddMinutes(30);
                return _cachedFreeModels;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Failed to fetch OpenRouter model catalog");
                _modelsCacheExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5);
                return _cachedFreeModels;
            }
            finally
            {
                ModelsLock.Release();
            }
        }

        private static bool IsUsableFreeModel(string id)
        {
            if (!id.EndsWith(":free", StringComparison.OrdinalIgnoreCase))
                return false;

            var lower = id.ToLowerInvariant();

            // Не берём узкие/неподходящие модели.
            if (lower.Contains("embed") || lower.Contains("whisper") || lower.Contains("tts") ||
                lower.Contains("image") || lower.Contains("audio") || lower.Contains("vision-only"))
            {
                return false;
            }

            return true;
        }

        private string? ApiKey
        {
            get
            {
                var key = _config["AI:ApiKey"];
                if (!string.IsNullOrWhiteSpace(key)) return key.Trim();

                key = _config["Openrouter:Key"];
                return string.IsNullOrWhiteSpace(key) ? null : key.Trim();
            }
        }

        public async Task<ProfileAnalysisResult> AnalyzeProfileAsync(string profileText, CancellationToken ct = default)
        {
            var prompt = $$"""
                          Проанализируй анкету пользователя сайта знакомств. 
                          Не выдумывай факты, используй только то, что есть в анкете.
                          Ответ дай кратко и по делу, на русском языке.

                          Верни JSON строго по схеме:
                          {
                            "Summary": "краткое описание анкеты в 1-2 предложениях",
                            "Strengths": ["сильная сторона 1", "сильная сторона 2"],
                            "Tips": ["совет по заполнению/общению 1", "совет 2"],
                            "DialogStarters": ["пример первого сообщения 1", "пример первого сообщения 2", "пример первого сообщения 3"]
                          }

                          Анкета:
                          {{profileText}}
                          """;

            var raw = await GenerateRawAsync(prompt, temperature: 0.7, maxTokens: 500, ct);
            var result = JsonSerializer.Deserialize<ProfileAnalysisResult>(
                raw,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            return result ?? throw new InvalidOperationException("AI-сервис вернул некорректный JSON.");
        }

        public async Task<List<string>> GenerateDialogStartersAsync(string profileText, CancellationToken ct = default)
        {
            if (!IsEnabled)
            {
                return [];
            }

            var prompt = $$"""
                          Ты помогаешь начать вежливый диалог на сайте знакомств.
                          На основе анкеты придумай 3 коротких первых сообщения от текущего пользователя собеседнику.

                          Правила:
                          - только русский язык;
                          - 1-2 предложения на каждое сообщение;
                          - без пошлости, без комментариев о внешности, без давления;
                          - без выдуманных фактов, опирайся только на анкету;
                          - сообщения должны быть разными по стилю (лёгкое, по интересам, про знакомство);
                          - не используй имена, если они не указаны явно.

                          Верни JSON строго по схеме:
                          {
                            "Starters": ["сообщение 1", "сообщение 2", "сообщение 3"]
                          }

                          Анкета:
                          {{profileText}}
                          """;

            try
            {
                var raw = await GenerateRawAsync(prompt, temperature: 0.8, maxTokens: 350, ct);
                var result = JsonSerializer.Deserialize<DialogStartersAiResult>(
                    raw,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                return result?.Starters?
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Select(CleanText)
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Where(s => s.Length <= 280)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(3)
                    .ToList() ?? [];
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "AI dialog starters unavailable, falling back to defaults");
                return [];
            }
        }

        private async Task<string> GenerateRawAsync(string prompt, double temperature, int maxTokens, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(ApiKey))
            {
                throw new InvalidOperationException("AI API key is not configured.");
            }

            Exception? lastError = null;
            var models = await ModelsToTryAsync(ct);

            foreach (var model in models)
            {
                try
                {
                    var request = new
                    {
                        model,
                        temperature,
                        max_tokens = maxTokens,
                        response_format = new { type = "json_object" },
                        messages = new object[]
                        {
                            new { role = "system", content = "Ты полезный ассистент. Отвечай только валидным JSON без markdown." },
                            new { role = "user", content = prompt }
                        }
                    };

                    using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/chat/completions")
                    {
                        Content = JsonContent.Create(request)
                    };

                    httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
                    httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

                    // OpenRouter recommends these headers; harmless if ignored.
                    httpRequest.Headers.TryAddWithoutValidation("HTTP-Referer", _config["Events:SiteBaseUrl"] ?? "https://made4love.ru");
                    httpRequest.Headers.TryAddWithoutValidation("X-Title", "Made4Love");

                    using var response = await _httpClient.SendAsync(httpRequest, ct);
                    var body = await response.Content.ReadAsStringAsync(ct);

                    if (!response.IsSuccessStatusCode)
                    {
                        var ex = new InvalidOperationException($"AI request failed ({model}): {(int)response.StatusCode} {response.ReasonPhrase}. {TrimForLog(body)}");

                        // Модель недоступна/лимит/временная ошибка — пробуем следующую free-модель.
                        if (response.StatusCode is System.Net.HttpStatusCode.NotFound
                            or System.Net.HttpStatusCode.TooManyRequests
                            or System.Net.HttpStatusCode.BadRequest
                            or System.Net.HttpStatusCode.PaymentRequired
                            or System.Net.HttpStatusCode.Forbidden
                            or System.Net.HttpStatusCode.BadGateway
                            or System.Net.HttpStatusCode.ServiceUnavailable
                            or System.Net.HttpStatusCode.GatewayTimeout)
                        {
                            lastError = ex;
                            _logger.LogWarning("AI model {Model} failed with {StatusCode}, trying fallback model", model, (int)response.StatusCode);
                            continue;
                        }

                        throw ex;
                    }

                    using var doc = JsonDocument.Parse(body);
                    var content = doc.RootElement
                        .GetProperty("choices")[0]
                        .GetProperty("message")
                        .GetProperty("content");

                    var text = content.ValueKind == JsonValueKind.String
                        ? content.GetString()
                        : content.GetRawText();

                    if (string.IsNullOrWhiteSpace(text))
                    {
                        throw new InvalidOperationException("Пустой ответ от AI-сервиса.");
                    }

                    return ExtractJson(text);
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
                {
                    lastError = ex;
                    _logger.LogWarning(ex, "AI model {Model} failed, trying fallback model", model);
                }
            }

            throw lastError ?? new InvalidOperationException("AI-сервис недоступен.");
        }

        private static string ExtractJson(string text)
        {
            var trimmed = text.Trim();

            // Иногда модель оборачивает JSON в ```json ... ```
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                var lines = trimmed.Split('\n')
                    .SkipWhile(l => l.StartsWith("```", StringComparison.Ordinal))
                    .TakeWhile(l => !l.StartsWith("```", StringComparison.Ordinal));
                trimmed = string.Join('\n', lines).Trim();
            }

            if (trimmed.StartsWith("{", StringComparison.Ordinal) && trimmed.EndsWith("}", StringComparison.Ordinal))
            {
                return trimmed;
            }

            var start = trimmed.IndexOf('{');
            var end = trimmed.LastIndexOf('}');
            if (start >= 0 && end > start)
            {
                return trimmed[start..(end + 1)];
            }

            return trimmed;
        }

        private static string CleanText(string value)
        {
            return value.Trim().Trim('"', '\'', '«', '»', '`');
        }

        private static string TrimForLog(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var trimmed = value.Trim();
            return trimmed.Length <= 500 ? trimmed : trimmed[..500] + "…";
        }
    }
}
