using Microsoft.Extensions.Configuration;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using FoodyTelegramBot.Services;

namespace FoodyTelegramBot;

public class Bot
{
    private readonly TelegramBotClient _botClient;
    private readonly HttpClient _httpClient;
    private readonly YandexAIService _yandexAIService;
    private CancellationTokenSource _cts;
    private readonly Dictionary<long, UserState> _userStates;

    // tokens
    private readonly string TelegramToken;
    private const string ApiKey = "YOUR_GEMINI_API_KEY";

    public Bot(IConfiguration configuration)
    {
        // for telegram
        _cts = new CancellationTokenSource();
        TelegramToken = configuration["Telegram:Token"]!;
        _botClient = new TelegramBotClient(TelegramToken, cancellationToken: _cts.Token);

        _httpClient = new HttpClient();
        _userStates = new Dictionary<long, UserState>();

        _yandexAIService = new YandexAIService(_httpClient, configuration);
    }

    public async Task Start()
    {
        _botClient.OnError += OnError;
        _botClient.OnMessage += OnMessage;
        _botClient.OnUpdate += OnUpdate;

        var me = await _botClient.GetMe();
        Console.WriteLine($"Start listening for @{me.Username}");
        Console.ReadLine();
        _cts.Cancel(); // stop the bot
    }

    async Task OnError(Exception exception, HandleErrorSource source)
    {
        Console.WriteLine(exception); // just dump the exception to the console
    }

    // method that handle messages received by the bot:
    async Task OnMessage(Message msg, UpdateType type)
    {
        var chatId = msg.Chat.Id;

        // Initialize user state if not exists
        if (!_userStates.ContainsKey(chatId))
        {
            _userStates[chatId] = new UserState();
        }

        // Check if user is in product input mode
        if (_userStates[chatId].IsEnteringProducts)
        {
            // Process product list input
            var products = msg.Text.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .ToList();

            if (products.Count > 0)
            {
                var response = "Вы ввели следующие продукты:\n" + string.Join("\n", products.Select((p, i) => $"{i + 1}. {p}"));
                await _botClient.SendMessage(msg.Chat, response);

                // Fetch recipes from the neural network
                var neuralNetworkRecipes = await FetchRecipesFromNeuralNetwork(products);

                // Send recipes from the neural network
                if (neuralNetworkRecipes.Count > 0)
                {
                    var neuralResponse = "🤖 *Рецепты от нейросети:*\n" +
                            string.Join("\n", neuralNetworkRecipes.Select(r => $"• {r.Title}"));
                    await _botClient.SendMessage(msg.Chat, neuralResponse, parseMode: ParseMode.Markdown);
                }
                else
                {
                    await _botClient.SendMessage(msg.Chat, "Извините, рецепты не найдены от нейросети.");
                }

                // Reset state
                _userStates[chatId].IsEnteringProducts = false;

                // Show menu again
                await ShowMainMenu(msg.Chat);
            }
            else
            {
                await _botClient.SendMessage(msg.Chat, "Пожалуйста, введите список продуктов через запятую:");
            }
            return;
        }

        // Handle start/menu messages
        if (msg.Text == "/start" || msg.Text == "/menu")
        {
            await ShowMainMenu(msg.Chat);
        }
    }

    async Task ShowMainMenu(Chat chat)
    {
        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🍳 Рецепты", "recipes"),
                InlineKeyboardButton.WithCallbackData("❓ Помощь", "help")
            }
        });

        await _botClient.SendMessage(
            chat,
            "🍳 *Добро пожаловать в FoodyBot ^.^*\n\nВыберите действие:",
            parseMode: ParseMode.Markdown,
            replyMarkup: keyboard
        );
    }

    // method that handle other types of updates received by the bot:
    async Task OnUpdate(Update update)
    {
        if (update is { CallbackQuery: { } query }) // non-null CallbackQuery
        {
            var chatId = query.Message!.Chat.Id;

            // Initialize user state if not exists
            if (!_userStates.ContainsKey(chatId))
            {
                _userStates[chatId] = new UserState();
            }

            await _botClient.AnswerCallbackQuery(query.Id, $"Вы выбрали: {query.Data}");

            switch (query.Data)
            {
                case "recipes":
                    // Set user state to entering products
                    _userStates[chatId].IsEnteringProducts = true;
                    await _botClient.SendMessage(
                        query.Message.Chat,
                        "🍅 Введите список продуктов через запятую:\n\nНапример: помидоры, огурцы, сыр, курица"
                    );
                    break;

                case "help":
                    await _botClient.SendMessage(
                        query.Message.Chat,
                        "❓ *Помощь*\n\n" +
                        "Я помогу вам найти рецепты по имеющимся продуктам.\n\n" +
                        "Как это работает:\n" +
                        "1. Нажмите кнопку '🍳 Рецепты'\n" +
                        "2. Введите продукты через запятую\n" +
                        "3. Я покажу вам подходящие рецепты\n\n" +
                        "Например: 'помидоры, огурцы, сыр'",
                        parseMode: ParseMode.Markdown
                    );
                    break;

                default:
                    await _botClient.SendMessage(query.Message.Chat, $"Неизвестная команда: {query.Data}");
                    break;
            }
        }
    }

    async Task<List<Recipe>> FetchRecipesFromNeuralNetwork(List<string> ingredients)
    {
        try
        {
            // Use Yandex AI to generate recipes
            var recipesResponse = await _yandexAIService.GenerateRecipesAsync(ingredients);

            // Parse the response and create Recipe objects
            var recipes = ParseYandexAIResponse(recipesResponse, ingredients);

            return recipes;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Neural network error: {ex.Message}");
            return new List<Recipe>();
        }
    }

    // Helper method to parse Yandex AI response
    private List<Recipe> ParseYandexAIResponse(string response, List<string> ingredients)
    {
        var recipes = new List<Recipe>();

        try
        {
            // Simple parsing - extract recipe titles from the response
            // This is a basic implementation that can be improved based on actual response format

            // Split response by lines and look for recipe titles
            var lines = response.Split('\n');
            var currentRecipe = new Recipe();
            var recipeCount = 0;

            foreach (var line in lines)
            {
                var trimmedLine = line.Trim();

                // Look for recipe titles (lines that start with numbers or contain "рецепт", "блюдо")
                if (trimmedLine.StartsWith("1.") || trimmedLine.StartsWith("2.") || trimmedLine.StartsWith("3.") ||
                    trimmedLine.Contains("Рецепт:") || trimmedLine.Contains("Название:") ||
                    trimmedLine.Length > 20 && char.IsUpper(trimmedLine[0]) &&
                    !trimmedLine.Contains(":") && !trimmedLine.Contains("-"))
                {
                    if (currentRecipe != null && !string.IsNullOrEmpty(currentRecipe.Title))
                    {
                        recipes.Add(currentRecipe);
                        recipeCount++;
                    }

                    // Extract title
                    var title = trimmedLine
                        .Replace("1.", "").Replace("2.", "").Replace("3.", "")
                        .Replace("Рецепт:", "").Replace("Название:", "")
                        .Trim();

                    if (!string.IsNullOrEmpty(title))
                    {
                        currentRecipe = new Recipe
                        {
                            Title = title,
                            UsedIngredientCount = ingredients.Count,
                            MissedIngredientCount = 0
                        };
                    }
                }

                // Stop after 3 recipes
                if (recipeCount >= 3)
                    break;
            }

            // Add the last recipe if it exists
            if (currentRecipe != null && !string.IsNullOrEmpty(currentRecipe.Title) && recipes.Count < 3)
            {
                recipes.Add(currentRecipe);
            }

            // If no recipes were found, create some generic ones
            if (recipes.Count == 0)
            {
                recipes = new List<Recipe>
                {
                    new Recipe { Title = "Салат из свежих овощей", UsedIngredientCount = ingredients.Count, MissedIngredientCount = 0 },
                    new Recipe { Title = "Овощное рагу", UsedIngredientCount = ingredients.Count, MissedIngredientCount = 1 },
                    new Recipe { Title = "Фруктовый десерт", UsedIngredientCount = ingredients.Count - 1, MissedIngredientCount = 2 }
                };
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error parsing Yandex AI response: {ex.Message}");
            // Fallback to mock recipes
            recipes = new List<Recipe>
            {
                new Recipe { Title = "Салат из свежих овощей", UsedIngredientCount = ingredients.Count, MissedIngredientCount = 0 },
                new Recipe { Title = "Овощное рагу", UsedIngredientCount = ingredients.Count, MissedIngredientCount = 1 },
                new Recipe { Title = "Фруктовый десерт", UsedIngredientCount = ingredients.Count - 1, MissedIngredientCount = 2 }
            };
        }

        return recipes;
    }

    // Helper method to parse neural network response (to be implemented)
    private List<Recipe> ParseNeuralNetworkResponse(string response)
    {
        // This method would parse the neural network response and create Recipe objects
        // Implementation depends on the specific API response format
        return new List<Recipe>();
    }
}
