using System.Text.Json;
using System.Text.Json.Serialization;

namespace LP.Server.Services
{
    public class OllamaRawResponse
    {
        [JsonPropertyName("response")]
        public string Response { get; set; } = string.Empty;

        [JsonPropertyName("done")]
        public bool Done { get; set; }
    }

    public class ProfileAnalysisResult
    {
        public string Summary { get; set; } = string.Empty;
        public List<string> Strengths { get; set; } = [];
        public List<string> Tips { get; set; } = [];
        public List<string> DialogStarters { get; set; } = [];
    }

    public class LocalAIService
    {
        private readonly HttpClient _httpClient;

        public LocalAIService(HttpClient httpClient)
        {
            _httpClient = httpClient;
            _httpClient.BaseAddress = new Uri("http://localhost:11434");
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

            var request = new
            {
                model = "qwen2.5:7b",
                options = new
                {
                    temperature = 0.7,
                    repeat_penalty = 1.2,
                    num_predict = 350
                },
                prompt,
                stream = false,
                format = "json"
            };

            var response = await _httpClient.PostAsJsonAsync("/api/generate", request, ct);
            response.EnsureSuccessStatusCode();

            var raw = await response.Content.ReadFromJsonAsync<OllamaRawResponse>(cancellationToken: ct);
            if (raw == null || string.IsNullOrWhiteSpace(raw.Response))
            {
                throw new InvalidOperationException("Пустой ответ от AI-сервиса.");
            }

            var result = JsonSerializer.Deserialize<ProfileAnalysisResult>(
                raw.Response,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            return result ?? throw new InvalidOperationException("AI-сервис вернул некорректный JSON.");
        }
    }
}
