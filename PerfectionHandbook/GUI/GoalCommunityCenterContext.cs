using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using PerfectionHandbook.GUI.Shared;
using PerfectionHandbook.Integration;
using PerfectionHandbook.Models;
using PerfectionHandbook.Reminders;
using StardewValley;
using StardewValley.Extensions;
using StardewValley.ItemTypeDefinitions;
using StardewValley.Menus;

namespace PerfectionHandbook.GUI;

public sealed partial record CommunityCenterBundleIngredient(ItemInfo Info, int Count, int Quality, bool Complete)
{
    public bool HasCount => Count > 1;
    public SDUISprite IngredientBorder =>
        new(DrawHelper.SafeLoad("LooseSprites\\JunimoNote"), new(Complete ? 620 : 512, 244, 18, 18));
    public SDUISprite? QualityStar = DrawHelper.GetQualityStar(Quality);
    public bool HasQualityStar => QualityStar != null;
}

public sealed record CommunityCenterBundleDisplay(
    string BundleKey,
    bool Needed,
    string BundleName,
    string BundleCompletionText,
    SDUISprite BundleIcon,
    IReadOnlyList<CommunityCenterBundleIngredient> BundleIngredients,
    string RoomName,
    int RoomOrder,
    Item? Reward
) : IPageDisplayEntry
{
    public override int GetHashCode() => BundleKey.GetHashCode();

    public readonly bool HasReward = Reward != null;
    public readonly SDUITooltipData Tooltip = new(Text: RoomName, Title: BundleName);
    public readonly ParsedItemData? RewardSprite = Reward != null ? ItemRegistry.GetData(Reward.QualifiedItemId) : null;
    public readonly bool HasRewardCount = Reward?.Stack > 1;
    public readonly int RewardCount = Reward?.Stack ?? 0;

    public ReminderEntry? Reminder { get; } =
        MenuHandler.Reminders.GetOrCreateEntry(ReminderEntryFactory.Kind_CommunityCenterBundle, BundleKey);

    public bool SearchMatch(string txt)
    {
        return BundleName.ContainsIgnoreCase(txt);
    }

    public void SetStatus(Farmer who) { }

    public void ToggleReminder() => MenuHandler.Reminders.ToggleEntryKeyChecked(Reminder);
}

public sealed class GoalCommunityCenterContext(IGoalContext goalCtx)
    : AbstractPageListContext<CommunityCenterBundleDisplay>(goalCtx, itemPerPageModifier: 3.0 / 8.0)
{
    protected override IReadOnlyList<CommunityCenterBundleDisplay> MakeAllDisplay()
    {
        List<CommunityCenterBundleDisplay> bundleDisplay = [];
        foreach ((string bundleKey, string bundleData) in Game1.netWorldState.Value.BundleData)
        {
            string[] bundleKeyParts = bundleKey.Split('/');
            int bundleId = Convert.ToInt32(bundleKeyParts[1]);
            if (!Game1.netWorldState.Value.Bundles.TryGetValue(bundleId, out bool[] completion))
            {
                continue;
            }
            // creating this to steal some parsing code
            Bundle bundle = new(bundleId, bundleData, completion, Point.Zero, "LooseSprites\\JunimoNote", null);
            // bundle.ingredients
            IReadOnlyList<CommunityCenterBundleIngredient> bundleIngredients = GetBundleIngredients(bundle);
            if (bundleIngredients.Count == 0)
                continue;
            SDUISprite bundleTx = GetBundleTexture(bundle);
            string roomDisplayName = bundleKeyParts[0] switch
            {
                "Pantry" => Game1.content.LoadString("Strings\\Locations:CommunityCenter_AreaName_Pantry"),
                "Crafts Room" => Game1.content.LoadString("Strings\\Locations:CommunityCenter_AreaName_CraftsRoom"),
                "Fish Tank" => Game1.content.LoadString("Strings\\Locations:CommunityCenter_AreaName_FishTank"),
                "Boiler Room" => Game1.content.LoadString("Strings\\Locations:CommunityCenter_AreaName_BoilerRoom"),
                "Bulletin Board" => Game1.content.LoadString(
                    "Strings\\Locations:CommunityCenter_AreaName_BulletinBoard"
                ),
                "Abandoned Joja Mart" => Game1.content.LoadString(
                    "Strings\\Locations:CommunityCenter_AreaName_AbandonedJojaMart"
                ),
                _ => "???",
            };
            int roomOrder = bundleKeyParts[0] switch
            {
                "Pantry" => 0,
                "Crafts Room" => 1,
                "Fish Tank" => 2,
                "Boiler Room" => 3,
                "Bulletin Board" => 4,
                "Abandoned Joja Mart" => 5,
                _ => 99,
            };
            CommunityCenterBundleDisplay display = new(
                bundleKey,
                !bundle.complete,
                Game1.content.LoadString("Strings\\UI:JunimoNote_BundleName", bundle.label),
                I18n.Ui_Fulfillment_Dipslay(
                    bundle.ingredients.Count(ing => ing.completed),
                    bundle.numberOfIngredientSlots
                ),
                bundleTx,
                bundleIngredients,
                roomDisplayName,
                roomOrder,
                bundle.rewardDescription.Split(' ').Length < 3 ? null : bundle.getReward()
            );
            bundleDisplay.Add(display);
        }
        return bundleDisplay.OrderBy(bundle => bundle.RoomOrder).ToList();
    }

    public static IReadOnlyList<CommunityCenterBundleIngredient> GetBundleIngredients(Bundle bundle)
    {
        List<CommunityCenterBundleIngredient> bundleIngredients = [];
        foreach (BundleIngredientDescription ingredient in bundle.ingredients)
        {
            if (string.IsNullOrEmpty(ingredient.id))
                continue;
            // no support for category for now
            string qId = ItemRegistry.ManuallyQualifyItemId(ingredient.id, "(O)");
            if (!ItemInfoCache.Cache.TryGetValue(qId, out ItemInfo? info))
            {
                info = new ItemInfo(ItemRegistry.GetDataOrErrorItem(qId));
            }
            bundleIngredients.Add(new(info, ingredient.stack, ingredient.quality, ingredient.completed));
        }
        return bundleIngredients;
    }

    public static SDUISprite GetBundleTexture(Bundle bundle)
    {
        int idx = bundle.bundleTextureIndexOverride >= 0 ? bundle.bundleTextureIndexOverride : bundle.bundleIndex;
        Texture2D tx = bundle.bundleTextureOverride ?? Game1.content.Load<Texture2D>("LooseSprites\\JunimoNote");
        int yOffset = bundle.bundleTextureOverride == null ? 180 : 0;
        SDUISprite bundleTx = new(
            tx,
            new Rectangle(idx * 16 * 2 % tx.Width, yOffset + 32 * (idx * 16 * 2 / tx.Width), 32, 32)
        );
        return bundleTx;
    }
}
