namespace FoodyTelegramBot;

public class Recipe
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public int UsedIngredientCount { get; set; }
    public int MissedIngredientCount { get; set; }
    public List<Ingredient> MissedIngredients { get; set; } = new List<Ingredient>();
    public List<Ingredient> UsedIngredients { get; set; } = new List<Ingredient>();
}