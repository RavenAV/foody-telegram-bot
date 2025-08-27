using System.Web;
using GenerativeAI;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace FoodyTelegramBot;

public class Bot
{
    private readonly TelegramBotClient _botClient;
    private readonly HttpClient _httpClient;
    //private readonly GenerativeModel _generativeModel;
    private CancellationTokenSource _cts;
    private readonly Dictionary<long, UserState> _userStates;

    // tokens
    private readonly string TelegramToken;
    private readonly string SpoonacularApiKey;
    private const string ApiKey = "YOUR_GEMINI_API_KEY";

    public Bot(IConfiguration configuration)
    {
        // for spoonacular
        SpoonacularApiKey = configuration["Spoonacular:ApiKey"]!;
        // for telegram
        _cts = new CancellationTokenSource();
        TelegramToken = configuration["Telegram:Token"]!;
        _botClient = new TelegramBotClient(TelegramToken, cancellationToken: _cts.Token);

        _httpClient = new HttpClient();
        _userStates = new Dictionary<long, UserState>();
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

                // Fetch recipes based on the entered products
                var recipes = await SearchSpoonacularRecipes(products);
                
                if (recipes.Count > 0)
                {
                    var recipeResponse = "Вот несколько рецептов, которые вы можете приготовить:\n" +
                                         string.Join("\n", recipes.Select(r => $"{r.Title} (Ингредиенты: {r.UsedIngredientCount}, Пропущенные: {r.MissedIngredientCount})"));
                    await _botClient.SendMessage(msg.Chat, recipeResponse);
                }
                else
                {
                    await _botClient.SendMessage(msg.Chat, "Извините, рецепты не найдены для введенных продуктов.");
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

    async Task<List<Recipe>> SearchSpoonacularRecipes(List<string> ingredients)
    {
        try
        {
            var ingredientsParam = HttpUtility.UrlEncode(string.Join(",", ingredients));
            var url = $"https://api.spoonacular.com/recipes/findByIngredients?ingredients={ingredientsParam}&ignorePantry=true&apiKey={SpoonacularApiKey}";
            if (string.IsNullOrEmpty(SpoonacularApiKey))
            {
                throw new Exception("Spoonacular API key is not configured.");
            }

            var response = await _httpClient.GetStringAsync(url);
            return JsonConvert.DeserializeObject<List<Recipe>>(response ?? string.Empty) ?? new List<Recipe>();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Spoonacular error: {ex.Message}");
            return new List<Recipe>();
        }
    }
}
