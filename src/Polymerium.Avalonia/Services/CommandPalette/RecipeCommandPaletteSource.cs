using System.Collections.Generic;
using FluentIcons.Common;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Pages;

namespace Polymerium.Avalonia.Services.CommandPalette;

public class RecipeCommandPaletteSource(
    PersistenceService persistenceService,
    NavigationService navigationService) : ICommandPaletteSource
{
    public int Order => 30;

    public CommandPaletteCategory Category => CommandPaletteCategory.Recipes;

    public IReadOnlyList<CommandPaletteItemModel> Collect()
    {
        var recipes = persistenceService.GetRecipes();
        var items = new List<CommandPaletteItemModel>(recipes.Count);
        foreach (var recipe in recipes)
        {
            var capturedId = recipe.Id;
            items.Add(new($"recipe:{recipe.Id}",
                          CommandPaletteCategory.Recipes,
                          recipe.Name,
                          Symbol.ListBar,
                          () => navigationService.Navigate<RecipePage>(capturedId),
                          recipe.Description));
        }

        return items;
    }
}
