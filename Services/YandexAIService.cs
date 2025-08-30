using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace FoodyTelegramBot.Services;

public class YandexAIService
{
    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly string _folderId;
    private readonly string _endpoint;

    public YandexAIService(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _apiKey = configuration["YandexAI:ApiKey"]!;
        _folderId = configuration["YandexAI:FolderId"]!;
        _endpoint = "https://llm.api.cloud.yandex.net/foundationModels/v1/completion";
    }

    public async Task<string> GenerateRecipesAsync(List<string> ingredients)
    {
        try
        {
            var prompt = CreateRecipePrompt(ingredients);

            var requestBody = new
            {
                modelUri = $"gpt://{_folderId}/yandexgpt-lite",
                completionOptions = new
                {
                    stream = false,
                    temperature = 0.3,
                    maxTokens = 2000
                },
                messages = new[]
                {
                    new
                    {
                        role = "system",
                        text = "Ты шеф-повар и эксперт по здоровому питанию. Генерируй рецепты на русском языке."
                    },
                    new
                    {
                        role = "user",
                        text = prompt
                    }
                }
            };

            var json = JsonSerializer.Serialize(requestBody);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            var request = new HttpRequestMessage(HttpMethod.Post, _endpoint)
            {
                Content = content
            };

            request.Headers.Add("Authorization", $"Api-Key {_apiKey}");
            request.Headers.Add("x-folder-id", _folderId);

            var response = await _httpClient.SendAsync(request);

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                var result = JsonSerializer.Deserialize<YandexAIResponse>(responseContent);
                return result?.Result?.Alternatives?.FirstOrDefault()?.Message?.Text ?? "Не удалось получить рецепты";
            }
            else
            {
                Console.WriteLine($"Yandex AI error: {response.StatusCode} - {await response.Content.ReadAsStringAsync()}");
                return "Ошибка при обращении к Яндекс ИИ";
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Yandex AI service error: {ex.Message}");
            return $"Ошибка сервиса: {ex.Message}";
        }
    }

    static string CreateRecipePrompt(List<string> ingredients)
    {
        return $"Сгенерируй 3 разнообразных рецепта на основе этих продуктов: {string.Join(", ", ingredients)}.\n\n" +
               "Для каждого рецепта предоставь:\n" +
               "1. Название рецепта\n" +
               "2. Краткое описание (1-2 предложения)\n" +
               "3. Ингредиенты с количеством\n" +
               "4. Пошаговое приготовление\n" +
               "5. Пищевую ценность (белки, жиры, углеводы, калории)\n\n" +
               "Рецепты должны быть:\n" +
               "- Подходящими для здорового питания\n" +
               "- Сбалансированными по БЖУ\n" +
               "- Простыми в приготовлении\n" +
               "- Вкусными и разнообразными\n\n" +
               "Форматируй ответ четко и структурированно.";
    }
}

public class YandexAIResponse
{
    public YandexAIResult? Result { get; set; }
}

public class YandexAIResult
{
    public List<YandexAIAlternative>? Alternatives { get; set; }
}

public class YandexAIAlternative
{
    public YandexAIMessage? Message { get; set; }
}

public class YandexAIMessage
{
    public string? Role { get; set; }
    public string? Text { get; set; }
}
