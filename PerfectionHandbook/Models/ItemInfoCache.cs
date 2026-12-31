using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using PerfectionHandbook.GUI.Shared;
using PerfectionHandbook.Integration;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Extensions;
using StardewValley.GameData.Crops;
using StardewValley.GameData.Locations;
using StardewValley.GameData.Objects;
using StardewValley.ItemTypeDefinitions;
using StardewValley.Locations;
using StardewValley.TokenizableStrings;

namespace PerfectionHandbook.Models;

public enum RecipeMode
{
    Crafting = 0,
    Both = 1,
    Cooking = 2,
}

public sealed record SpawnFishParsedReq(
    int MinFishing,
    bool? Rain,
    IReadOnlySet<(int, int)> TimeRanges,
    IReadOnlyList<string>? CrabPotGroups = null
);

public sealed record NeededForInfo(int Count, CraftingRecipe Recipe, ItemInfo ResultItem);

public sealed record NeededForInfoGroup(
    ItemInfo ReprInfo,
    string RawId,
    string CraftingDesc,
    Func<NeededForInfoGroup, PlayerOwned, bool, int> GetOwnedFunc
)
{
    public readonly List<NeededForInfo> NeededFor = [];
    public SDUISprite? ReprIcon = null;
    public SDUISprite Repr => ReprIcon ?? ReprInfo.Sprite;

    public List<NeededForInfo> GetNotYetCrafted(Farmer who, RecipeMode recipeMode)
    {
        List<NeededForInfo> notYetCrafted = [];
        foreach (NeededForInfo needed in NeededFor)
        {
            if (recipeMode == RecipeMode.Crafting && needed.Recipe.isCookingRecipe)
                continue;
            if (recipeMode == RecipeMode.Cooking && !needed.Recipe.isCookingRecipe)
                continue;
            if (needed.Recipe.GetRecipeCraftedCount(needed.ResultItem, who) <= 0)
            {
                notYetCrafted.Add(needed);
            }
        }
        return notYetCrafted;
    }

    public int GetOwned(PlayerOwned owned, bool fridgeOnly) => GetOwnedFunc(this, owned, fridgeOnly);
}

public sealed record CraftingRecipeWithNeeds(
    CraftingRecipe Recipe,
    IReadOnlyList<(NeededForInfoGroup, NeededForInfo)> Needs,
    bool Excluded
);

public sealed record ItemInfo(ParsedItemData Datum)
{
    public readonly Item ReprItem = ItemRegistry.Create(Datum.QualifiedItemId);
    public readonly bool IsPotentialShipped = ItemInfoCache.IsPotentialBasicShipped(Datum);
    public bool IsMuseumDonation = ItemInfoCache.IsMuseumDonation(Datum);
    public bool IsCatchableFish = ItemInfoCache.IsCatchableFish(Datum);
    public bool IsCatchableFishRequired = ItemInfoCache.IsCatchableFish(Datum, true);
    public string DisplayName => TokenParser.ParseText(Datum.DisplayName) ?? Datum.DisplayName;

    public bool CountForPolyculture = false;
    public bool CountForMonoculture = false;

    public List<CraftingRecipeWithNeeds> FromRecipe = [];
    public Dictionary<string, CropData> FromCrop = [];
    public List<(LocationInfo, SpawnFishData)> FromFishing = [];
    public SpawnFishParsedReq? FishReq = null;
    public SDUISprite Sprite => new(Datum.GetTexture(), Datum.GetSourceRect());

    public bool SearchMatch(string txt)
    {
        return Datum.DisplayName.ContainsIgnoreCase(txt);
    }
}

public static class ItemInfoCache
{
    private static readonly HashTracker hashObject = new(
        nameof(Game1.objectData),
        static () => Game1.objectData.GetHashCode()
    );
    private static readonly HashTracker hashCooking = new(
        nameof(CraftingRecipe.cookingRecipes),
        static () => CraftingRecipe.cookingRecipes.GetHashCode()
    );
    private static readonly HashTracker hashCrafting = new(
        nameof(CraftingRecipe.craftingRecipes),
        static () => CraftingRecipe.craftingRecipes.GetHashCode()
    );
    private static readonly HashTracker hashCrop = new(
        nameof(Game1.cropData),
        static () => Game1.cropData.GetHashCode()
    );
    private static readonly InvalidateTracker invalFish = InvalidateTracker.GetInvalidateTracker("Data/Fish");
    private static int lastLocationUpdatedTick = -2;

    #region spacecore
    private static CraftingRecipe Vanilla_MakeCraftingRecipe(string recipeId, bool isCooking) =>
        new(recipeId, isCooking);

    private static bool isSpacecore = false;
    internal static Func<string, bool, CraftingRecipe> MakeCraftingRecipe = Vanilla_MakeCraftingRecipe;
    #endregion

    #region PerfectionExclusions
    private static Delegate? getPerfectionExclusionsRecipes = null;

    public static HashSet<string>? GetPerfectionExclusionsRecipes(bool isCooking)
    {
        if (getPerfectionExclusionsRecipes == null)
            return null;
        dynamic? recipes = getPerfectionExclusionsRecipes.DynamicInvoke();
        if (recipes == null)
            return null;
        HashSet<string> recipesList = [];
        foreach (dynamic values in recipes.Values)
        {
            if (isCooking)
            {
                if (values.CookingRecipes != null)
                {
                    recipesList.AddRange((List<string>)values.CookingRecipes);
                }
            }
            else
            {
                if (values.CookingRecipes != null)
                {
                    recipesList.AddRange((List<string>)values.CraftingRecipes);
                }
            }
        }
        return recipesList;
    }
    #endregion


    public static void Setup()
    {
        if (
            ModEntry.help.ModRegistry.Get("spacechase0.SpaceCore") is IModInfo modInfo1
            && modInfo1.GetType()?.GetProperty("Mod")?.GetValue(modInfo1) is IMod mod1
        )
        {
            Assembly assembly = mod1.GetType().Assembly;
            if (
                assembly
                    .GetType("SpaceCore.Patches.CraftingRecipePatcher")
                    ?.GetMethod("RedirectedCreateRecipe", BindingFlags.Static | BindingFlags.NonPublic)
                is MethodInfo makeCraft
            )
            {
                ModEntry.Log($"Create recipes with: {makeCraft}");
                cache = null;
                isSpacecore = true;
                MakeCraftingRecipe = makeCraft.CreateDelegate<Func<string, bool, CraftingRecipe>>();
            }
        }
        else
        {
            ModEntry.Log($"Create recipes with: vanilla");
        }

        if (
            ModEntry.help.ModRegistry.Get("rokugin.perfectionexclusions") is IModInfo modInfo2
            && modInfo2.GetType()?.GetProperty("Mod")?.GetValue(modInfo2) is IMod mod2
        )
        {
            Assembly assembly = mod2.GetType().Assembly;
            if (
                assembly
                    .GetType("PerfectionExclusions.Framework.AssetManager")
                    ?.GetProperty("Recipes", BindingFlags.Static | BindingFlags.Public)
                    ?.GetGetMethod()
                is MethodInfo getRecipes
            )
            {
                ModEntry.Log($"Applying rokugin.perfectionexclusions rules");
                getPerfectionExclusionsRecipes = getRecipes.CreateDelegate<Func<dynamic>>();
            }
        }
    }

    private static Dictionary<string, ItemInfo>? cache = null;
    public static IReadOnlyDictionary<string, ItemInfo> Cache => GetItemInfo();
    private static readonly Dictionary<string, NeededForInfoGroup> neededForRecipe = [];
    public static Dictionary<string, NeededForInfoGroup> NeededForRecipe
    {
        get
        {
            GetItemInfo();
            return neededForRecipe;
        }
    }

    internal static IReadOnlyDictionary<string, ItemInfo> GetItemInfo()
    {
        Stopwatch? stopwatch = null;

        Dictionary<string, ItemInfo> cacheRet;
        bool useCached = false;
        if (hashObject.CheckChanged() || cache == null)
        {
            stopwatch = Stopwatch.StartNew();
            cacheRet = cache = RefreshCache();
        }
        else
        {
            cacheRet = cache;
            useCached = true;
        }

        UpdateFromRecipes(cacheRet, useCached);
        UpdateFromCrop(cacheRet, useCached);
        UpdateFromLocation(cacheRet, useCached);
        UpdateFishReq(cacheRet, useCached);

        if (stopwatch != null)
            ModEntry.Log($"ItemInfoCache({Game1.ticks}): refreshed in {stopwatch.Elapsed}");
        return cacheRet;
    }

    private static Dictionary<string, ItemInfo> RefreshCache()
    {
        Dictionary<string, ItemInfo> newCache = [];
        // objects
        foreach (ParsedItemData datum in ItemRegistry.GetObjectTypeDefinition().GetAllData())
        {
            newCache[datum.QualifiedItemId] = new(datum);
        }
        cache = newCache;
        return cache;
    }

    public static int GetRecipeCraftedCount(this CraftingRecipe recipe, ItemInfo itemInfo, Farmer who)
    {
        if (recipe.isCookingRecipe)
        {
            if (!who.cookingRecipes.ContainsKey(recipe.name))
                return -1;
            return who.recipesCooked.GetValueOrDefault(itemInfo.Datum.ItemId, 0);
        }
        else
        {
            if (who.craftingRecipes.TryGetValue(recipe.name, out int crafted))
            {
                return crafted;
            }
            else
            {
                return -1;
            }
        }
    }

    private static void UpdateFromRecipes(Dictionary<string, ItemInfo> cacheRet, bool useCached)
    {
        bool cookingChanged = hashCooking.CheckChanged();
        bool craftingChanged = hashCrafting.CheckChanged();
        if (!cookingChanged && !craftingChanged && useCached)
            return;

        ModEntry.LogDebug($"UpdateFromRecipes({useCached})");
        // when using prior cache, clear previous recipe data
        if (useCached)
        {
            foreach (ItemInfo itemInfo in cacheRet.Values)
            {
                itemInfo.FromRecipe.Clear();
            }
        }
        neededForRecipe.Clear();
        // cooking
        PopulateRecipes(cacheRet, true);
        // crafting
        PopulateRecipes(cacheRet, false);
        static void PopulateRecipes(Dictionary<string, ItemInfo> newCache, bool isCooking)
        {
            HashSet<string>? perfectionExcluded = GetPerfectionExclusionsRecipes(isCooking);
            dynamic? spacecoreVAE = null;
            if (isSpacecore)
            {
                string assetName = isCooking
                    ? "spacechase0.SpaceCore/CookingRecipeOverrides"
                    : "spacechase0.SpaceCore/CraftingRecipeOverrides";
                if (Game1.content.DoesAssetExist<dynamic>(assetName))
                {
                    spacecoreVAE = Game1.content.Load<dynamic>(assetName);
                }
            }
            Dictionary<string, string> recipeBase = isCooking
                ? CraftingRecipe.cookingRecipes
                : CraftingRecipe.craftingRecipes;
            foreach ((string recipeId, string recipeData) in recipeBase)
            {
                CraftingRecipe recipe = MakeCraftingRecipe(recipeId, isCooking);

                Item reprItem = recipe.createItem(); // must do this to account for spacecore
                ParsedItemData datum = ItemRegistry.GetDataOrErrorItem(reprItem.QualifiedItemId);
                if (!newCache.TryGetValue(datum.QualifiedItemId, out ItemInfo? itemInfo))
                {
                    itemInfo = new(datum);
                    newCache[datum.QualifiedItemId] = itemInfo;
                }

                if (isCooking)
                {
                    string vanillaCookedId = ArgUtility.SplitBySpaceAndGet(ArgUtility.Get(recipeData.Split('/'), 2), 0);
                    if (vanillaCookedId != datum.ItemId)
                    {
                        ModEntry.Log(
                            $"Mismatched cooking recipe output item '{recipeId}': {vanillaCookedId} != {datum.ItemId}, this could prevent perfection!",
                            LogLevel.Warn
                        );
                    }
                }

                List<(NeededForInfoGroup, NeededForInfo)> needs = [];

                foreach ((string ingrediantId, int count) in recipe.recipeList)
                {
                    string? key = null;
                    Func<NeededForInfoGroup?>? makeNeedForInfoGroup = null;
                    if (int.TryParse(ingrediantId, out int ingredientNum))
                    {
                        if (ingredientNum == -777)
                        {
                            if (
                                !TryMakeNeededFor_WildSeeds(
                                    newCache,
                                    recipe,
                                    ingrediantId,
                                    ref key,
                                    ref makeNeedForInfoGroup
                                )
                            )
                            {
                                continue;
                            }
                        }
                        else if (ingredientNum < 0)
                        {
                            TryMakeNeededFor_Category(
                                newCache,
                                recipe,
                                ingrediantId,
                                ingredientNum,
                                ref key,
                                ref makeNeedForInfoGroup
                            );
                        }
                    }
                    if (key == null)
                    {
                        string qId = ItemRegistry.QualifyItemId(ingrediantId);
                        if (qId == null)
                        {
                            if (
                                !TryMakeNeededFor_SpacecoreContextTag(
                                    newCache,
                                    spacecoreVAE,
                                    recipeId,
                                    recipe,
                                    ingrediantId,
                                    ref key,
                                    ref makeNeedForInfoGroup
                                )
                            )
                            {
                                continue;
                            }
                        }
                        else
                        {
                            if (
                                !TryMakeNeededFor_SpecificItem(
                                    newCache,
                                    qId,
                                    ingrediantId,
                                    ref key,
                                    ref makeNeedForInfoGroup
                                )
                            )
                            {
                                continue;
                            }
                        }
                    }
                    if (makeNeedForInfoGroup == null)
                        continue;
                    if (!neededForRecipe.TryGetValue(key, out NeededForInfoGroup? neededForGroup))
                    {
                        neededForGroup = makeNeedForInfoGroup();
                        if (neededForGroup == null)
                            continue;
                        neededForRecipe[key] = neededForGroup;
                    }
                    NeededForInfo neededFor = new(count, recipe, itemInfo);
                    neededForGroup.NeededFor.Add(neededFor);
                    needs.Add((neededForGroup, neededFor));
                }

                itemInfo.FromRecipe.Add(new(recipe, needs, perfectionExcluded?.Contains(recipe.name) ?? false));
            }

            static bool TryMakeNeededFor_WildSeeds(
                Dictionary<string, ItemInfo> newCache,
                CraftingRecipe recipe,
                string ingrediantId,
                [NotNullWhen(true)] ref string? key,
                [NotNullWhen(true)] ref Func<NeededForInfoGroup?>? makeNeedForInfoGroup
            )
            {
                if (!newCache.TryGetValue("(O)495", out ItemInfo? ingredientInfo))
                    return false;
                key = $"{ModEntry.ModId}/wild_seeds";
                makeNeedForInfoGroup = () =>
                {
                    return new NeededForInfoGroup(
                        ingredientInfo,
                        ingrediantId,
                        recipe.getNameFromIndex(ingrediantId),
                        static (info, owned, fridgeOnly) =>
                        {
                            int ownedCount = 0;
                            if (owned.TryGetOwnedCount("(O)495", fridgeOnly, out int count))
                                ownedCount += count;
                            if (owned.TryGetOwnedCount("(O)496", fridgeOnly, out count))
                                ownedCount += count;
                            if (owned.TryGetOwnedCount("(O)497", fridgeOnly, out count))
                                ownedCount += count;
                            if (owned.TryGetOwnedCount("(O)495", fridgeOnly, out count))
                                ownedCount += count;
                            return ownedCount;
                        }
                    );
                };
                return true;
            }

            static bool TryMakeNeededFor_Category(
                Dictionary<string, ItemInfo> newCache,
                CraftingRecipe recipe,
                string ingrediantId,
                int ingredientNum,
                [NotNullWhen(true)] ref string? key,
                [NotNullWhen(true)] ref Func<NeededForInfoGroup?>? makeNeedForInfoGroup
            )
            {
                key = $"{ModEntry.ModId}/category_{ingredientNum}";
                makeNeedForInfoGroup = () =>
                {
                    ItemInfo? ingredientInfo = newCache.Values.FirstOrDefault(itemInfo =>
                        itemInfo.Datum.Category == ingredientNum
                    );
                    if (ingredientInfo == null)
                        return null;
                    string craftingDesc = recipe.getNameFromIndex(ingrediantId);
                    if (craftingDesc == "???")
                    {
                        craftingDesc = SObject.GetCategoryDisplayName(ingredientNum);
                    }
                    return new NeededForInfoGroup(
                        ingredientInfo,
                        ingrediantId,
                        craftingDesc,
                        static (info, owned, fridgeOnly) =>
                        {
                            int ownedCount = 0;
                            foreach ((string itemId, OwnedItemGroup group) in owned.OwnedGroups)
                            {
                                if (group.CountRepr.Category.ToString() == info.RawId)
                                    ownedCount += fridgeOnly
                                        ? group.CountReprFridgeOnly.ReprStack
                                        : group.CountReprWithoutInventory.ReprStack;
                            }
                            return ownedCount;
                        }
                    );
                };
                return true;
            }

            static bool TryMakeNeededFor_SpecificItem(
                Dictionary<string, ItemInfo> newCache,
                string qId,
                string ingrediantId,
                [NotNullWhen(true)] ref string? key,
                [NotNullWhen(true)] ref Func<NeededForInfoGroup?>? makeNeedForInfoGroup
            )
            {
                if (!newCache.TryGetValue(qId, out ItemInfo? ingredientInfo))
                    return false;
                key = qId;
                makeNeedForInfoGroup = () =>
                {
                    return new NeededForInfoGroup(
                        ingredientInfo,
                        ingrediantId,
                        ingredientInfo.ReprItem.DisplayName,
                        static (info, owned, fridgeOnly) =>
                        {
                            if (owned.TryGetOwnedCount(info.ReprInfo.Datum.QualifiedItemId, fridgeOnly, out int count))
                                return count;
                            return 0;
                        }
                    );
                };
                return true;
            }

            static bool TryMakeNeededFor_SpacecoreContextTag(
                Dictionary<string, ItemInfo> newCache,
                dynamic? spacecoreVAE,
                string recipeId,
                CraftingRecipe recipe,
                string ingrediantId,
                [NotNullWhen(true)] ref string? key,
                [NotNullWhen(true)] ref Func<NeededForInfoGroup?>? makeNeedForInfoGroup
            )
            {
                // can't move any of this into a static func rip
                if (spacecoreVAE == null)
                {
                    if (!MenuHandler.IsPreloading)
                        ModEntry.Log($"Invalid ingredient '{ingrediantId}' for recipe '{recipe.name}'.", LogLevel.Warn);
                    return false;
                }
                // spacecore recipe overrides?
                key = $"{ModEntry.ModId}/contexttag_{ingrediantId}";
                makeNeedForInfoGroup = () =>
                {
                    SDUISprite? reprIcon = null;
                    ItemInfo? ingredientInfo = null;
                    string craftingDesc = ingrediantId;
                    if (spacecoreVAE.ContainsKey(recipeId))
                    {
                        dynamic spacecoreVAERecipe = spacecoreVAE[recipeId];
                        dynamic? spacecoreVAEIngredient = null;
                        foreach (dynamic ing in spacecoreVAERecipe.Ingredients)
                        {
                            if (ing.Value == ingrediantId)
                            {
                                spacecoreVAEIngredient = ing;
                                break;
                            }
                        }
                        if (spacecoreVAEIngredient != null)
                        {
                            craftingDesc = TokenParser.ParseText(spacecoreVAEIngredient.OverrideText);
                            if (spacecoreVAEIngredient.OverrideTexturePath != null)
                            {
                                reprIcon = new(
                                    DrawHelper.SafeLoad(spacecoreVAEIngredient.OverrideTexturePath),
                                    spacecoreVAEIngredient.OverrideTextureRect
                                );
                                ingredientInfo = newCache.Values.First(); // weeds
                            }
                        }
                    }
                    if (ingredientInfo == null)
                    {
                        ingredientInfo = newCache.Values.FirstOrDefault(itemInfo =>
                            itemInfo.ReprItem.HasContextTag(ingrediantId)
                        );
                        if (ingredientInfo == null)
                        {
                            if (!MenuHandler.IsPreloading)
                                ModEntry.Log(
                                    $"Invalid ingredient '{ingrediantId}' for recipe '{recipe.name}'.",
                                    LogLevel.Warn
                                );
                            return null;
                        }
                    }
                    return new NeededForInfoGroup(
                        ingredientInfo,
                        ingrediantId,
                        craftingDesc,
                        static (info, owned, fridgeOnly) =>
                        {
                            int ownedCount = 0;
                            foreach ((string itemId, OwnedItemGroup group) in owned.OwnedGroups)
                            {
                                if (group.CountRepr.HasContextTag(info.RawId))
                                    ownedCount += fridgeOnly
                                        ? group.CountReprFridgeOnly.ReprStack
                                        : group.CountReprWithoutInventory.ReprStack;
                            }
                            return ownedCount;
                        }
                    )
                    {
                        ReprIcon = reprIcon,
                    };
                };
                return true;
            }
        }
    }

    private static void UpdateFromCrop(Dictionary<string, ItemInfo> cacheRet, bool useCached)
    {
        if (!hashCrop.CheckChanged() && useCached)
            return;
        // when using prior cache, clear previous crop data
        if (useCached)
            foreach (ItemInfo itemInfo in cacheRet.Values)
            {
                itemInfo.CountForMonoculture = false;
                itemInfo.CountForPolyculture = false;
                itemInfo.FromCrop.Clear();
            }
        IAssetName cropSheetName = ModEntry.help.GameContent.ParseAssetName(Game1.cropSpriteSheet.Name);
        foreach ((string seedId, CropData cropData) in Game1.cropData)
        {
            // hardcoding: skip vanilla wild seeds
            if (cropSheetName.IsEquivalentTo(cropData.Texture) && cropData.SpriteIndex == 23)
                continue;
            string? qId = ItemRegistry.QualifyItemId(cropData.HarvestItemId);
            if (qId == null)
            {
                ModEntry.LogOnce(
                    $"Failed to qualify HarvestItemId '{cropData.HarvestItemId}' from crop '{seedId}'",
                    LogLevel.Warn
                );
                continue;
            }
            if (!cacheRet.TryGetValue(qId, out ItemInfo? itemInfo))
            {
                continue;
            }
            itemInfo.CountForPolyculture |= cropData.CountForPolyculture;
            itemInfo.CountForMonoculture |= cropData.CountForMonoculture;
            itemInfo.FromCrop[seedId] = cropData;
        }
    }

    internal static void ClearLocationCache()
    {
        if (cache == null)
            return;
        foreach (ItemInfo itemInfo in cache.Values)
        {
            itemInfo.FromFishing.Clear();
        }
    }

    private static void UpdateFromLocation(Dictionary<string, ItemInfo> cacheRet, bool useCached)
    {
        if (!Context.IsWorldReady)
            return;
        if (!LocationInfoCache.CheckLastUpdatedTick(ref lastLocationUpdatedTick) && useCached)
            return;
        if (useCached)
            foreach (ItemInfo itemInfo in cacheRet.Values)
            {
                itemInfo.FromFishing.Clear();
            }
        ModEntry.LogDebug($"UpdateFromLocation({useCached})");

        foreach (LocationInfo locationInfo in LocationInfoCache.Cache.Values)
        {
            if (!(locationInfo.Fishes?.Any() ?? false))
                continue;
            foreach ((string qId, SpawnFishData spawnFishData) in locationInfo.Fishes)
            {
                if (cacheRet.TryGetValue(qId, out ItemInfo? itemInfo))
                {
                    itemInfo.FromFishing.Add((locationInfo, spawnFishData));
                }
            }
        }
    }

    private static void UpdateFishReq(Dictionary<string, ItemInfo> cacheRet, bool useCached)
    {
        if (!invalFish.CheckChanged() && useCached)
            return;
        Dictionary<string, string> allFishData = DataLoader.Fish(Game1.content);
        foreach (ItemInfo itemInfo in cacheRet.Values)
        {
            itemInfo.FishReq = null;
            if (!itemInfo.IsCatchableFish)
                continue;
            if (!allFishData.TryGetValue(itemInfo.Datum.ItemId, out string? fishReqStr))
                continue;

            string[] fishReqs = fishReqStr.Split('/');

            List<string>? crabPotsList = null;
            HashSet<(int, int)> timeRanges = [];

            if (
                ArgUtility.Get(fishReqs, 1) == "trap"
                && ArgUtility.TryGet(fishReqs, 4, out string crabPots, out _, name: "string crabPots")
            )
            {
                crabPotsList = ArgUtility.SplitBySpace(crabPots).ToList();
            }

            if (
                ArgUtility.TryGet(
                    fishReqs,
                    5,
                    out string rawTimeSpansStr,
                    out _,
                    allowBlank: true,
                    "string rawTimeSpans"
                )
            )
            {
                string[] rawTimeSpans = ArgUtility.SplitBySpace(rawTimeSpansStr);
                for (int i = 0; i < rawTimeSpans.Length; i += 2)
                {
                    if (
                        !ArgUtility.TryGetInt(rawTimeSpans, i, out var startTime, out _, "int startTime")
                        || !ArgUtility.TryGetInt(rawTimeSpans, i + 1, out var endTime, out _, "int endTime")
                    )
                        break;
                    timeRanges.Add((startTime, endTime));
                }
            }

            bool? rain = null;
            if (ArgUtility.TryGet(fishReqs, 7, out string weather, out _, allowBlank: true, "string weather"))
            {
                if (weather == "rainy")
                    rain = true;
                else if (weather == "sunny")
                    rain = false;
            }

            ArgUtility.TryGetInt(fishReqs, 12, out int minFishing, out _, "int minFishingLevel");

            itemInfo.FishReq = new(minFishing, rain, timeRanges, crabPotsList);
        }
    }

    public static bool IsPotentialBasicShipped(ParsedItemData datum)
    {
        if (datum.IsErrorItem)
            return false;
        if (datum.GetItemTypeId() != ItemRegistry.type_object)
            return false;
        int category = datum.Category;
        return category != SObject.CookingCategory
            && category != SObject.GemCategory
            && SObject.isPotentialBasicShipped(datum.ItemId, category, datum.ObjectType);
    }

    internal static bool IsMuseumDonation(ParsedItemData datum)
    {
        if (datum.IsErrorItem)
            return false;
        if (datum.GetItemTypeId() != ItemRegistry.type_object)
            return false;
        return LibraryMuseum.IsItemSuitableForDonation(datum.ItemId, checkDonatedItems: false);
    }

    internal static bool IsCatchableFish(ParsedItemData datum, bool requiredOnly = false)
    {
        if (datum.IsErrorItem)
            return false;
        return datum.ObjectType == "Fish"
            && (!requiredOnly || !(datum.RawData is ObjectData { ExcludeFromFishingCollection: not false }));
    }
}
