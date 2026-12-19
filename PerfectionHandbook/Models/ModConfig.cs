using PerfectionHandbook.Integration;
using PerfectionHandbook.Reminders;
using StardewModdingAPI;
using StardewModdingAPI.Utilities;

namespace PerfectionHandbook.Models;

public sealed class ModConfig
{
    internal const int DEFAULT_CARD_X = 1480;
    internal const int DEFAULT_CARD_Y = 680;
    public int RowPerPage { get; set; } = 16;
    public KeybindList ShowHandbookKey { get; set; } = KeybindList.Parse("RightShift+H");
    public int AutoExportCardPeriod { get; set; } = 7;
    public int CardWidth { get; set; } = DEFAULT_CARD_X;
    public bool StrictItemOwnedCheck { get; set; } = false;
    public bool CookingFromFridgeOnly { get; set; } = false;
    public bool EnableModNames { get; set; } = true;
    public KeybindList RemindersToggleKey { get; set; } = KeybindList.Parse("LeftShift+H");
    public KeybindList RemindersEditModifierKey { get; set; } = new KeybindList();
    public int RemindersMaxCount { get; set; } = 12;
    public bool RemindersDefaultExpanded { get; set; } = true;
    public bool ImmersiveMode { get; set; } = false;
    public SDUINineGridPlacement RemindersHUDPosition
    {
        get => field;
        set
        {
            field = value;
            foreach ((_, RemindersHUD reminderHud) in MenuHandler.reminders.GetActiveValues())
            {
                reminderHud.Reposition();
            }
        }
    } = new(SDUIAlignment.Start, SDUIAlignment.Start, new(64, 96));

    public void Register(IManifest mod)
    {
        if (
            ModEntry.help.ModRegistry.GetApi<IGenericModConfigMenuApi>("spacechase0.GenericModConfigMenu")
            is not IGenericModConfigMenuApi gmcm
        )
        {
            return;
        }
        gmcm.Register(
            mod,
            reset: () =>
            {
                ShowHandbookKey = KeybindList.Parse("RightShift+H");
                RemindersToggleKey = KeybindList.Parse("LeftShift+H");
                RemindersEditModifierKey = KeybindList.Parse("LeftAlt");
                ModEntry.help.WriteConfig(this);
            },
            save: () =>
            {
                ModEntry.help.WriteConfig(this);
            }
        );
        gmcm.AddBoolOption(
            mod,
            () => ImmersiveMode,
            (value) => ImmersiveMode = value,
            I18n.Config_Name_ImmersiveMode,
            I18n.Config_Desc_ImmersiveMode
        );
        gmcm.AddKeybindList(
            mod,
            () => ShowHandbookKey,
            (value) => ShowHandbookKey = value,
            I18n.Config_Name_ShowHandbookKey,
            I18n.Config_Desc_ShowHandbookKey
        );
        gmcm.AddKeybindList(
            mod,
            () => RemindersToggleKey,
            (value) => RemindersToggleKey = value,
            () => $"{I18n.Config_Section_Reminders()} {I18n.Config_Name_RemindersToggleKey()}",
            I18n.Config_Desc_RemindersToggleKey
        );
        gmcm.AddKeybindList(
            mod,
            () => RemindersEditModifierKey,
            (value) => RemindersEditModifierKey = value,
            () => $"{I18n.Config_Section_Reminders()} {I18n.Config_Name_RemindersEditModifierKey()}",
            I18n.Config_Desc_RemindersEditModifierKey
        );
        gmcm.AddParagraph(mod, I18n.Config_Gmcm_MoreConfigs);
    }
}
