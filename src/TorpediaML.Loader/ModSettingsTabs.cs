using System.Reflection;
using System.Runtime.CompilerServices;
using Brutal.ImGuiApi;
using HarmonyLib;
using Torpedia.Ui;

namespace TorpediaML;

/// <summary>
/// Two tabs after the game's own in its Settings window: TorpediaML, with TorpediaML's settings, and Mod settings, with
/// a drop-down of the code mods that have settings and the chosen mod's settings. An edit is held until the player
/// presses the window's Apply, Discard or Default, as the game's own settings are.
/// </summary>
internal static class ModSettingsTabs
{
    // Static fields of game types have no initializer, so a game without them cannot break this class's static
    // constructor and with it the prefix's guard.
    private static TabEntry[]? _tabs;

    // The drop-down options of each choice setting, built the first time it is drawn.
    private static Dictionary<ModSetting<string>, ComboOptions<int>>? _choices;

    // The mods with a drawn setting, by name, and the search box of their drop-down.
    private static List<ModSettings>? _mods;

    private static TableSearch? _modSearch;

    // The id of the mod chosen on the Mod settings tab, kept for the session.
    private static string? _selectedMod;

    // Set while the prefix calls the original, so that call is not extended again.
    private static bool _inside;

    private static bool _failed;

    // Whether one of the game's own settings has a change not applied, as the game's HasPendingChanges last found.
    // True until that getter is patched and read, so the game's apply always runs without the patch.
    private static bool _gamePending = true;

    // The key of the TorpediaML tab; the Mod settings tab is the next one.
    private static int _firstKey = int.MaxValue;

    /// <summary>
    /// Patches the game's tab row so the Settings window shows the two tabs.
    /// </summary>
    public static void Install()
    {
        new Harmony("TorpediaML").Patch(
            AccessTools.Method(typeof(TabWidgets), nameof(TabWidgets.Tabs), [typeof(ImString), typeof(int).MakeByRefType(), typeof(ReadOnlySpan<TabEntry>), typeof(bool), typeof(TabSizing)])
                ?? throw new MissingMethodException("Torpedia.Ui.TabWidgets.Tabs was not found."),
            prefix: new HarmonyMethod(typeof(ModSettingsTabs), nameof(BeforeTabs)));
    }

    /// <summary>
    /// Patches the Settings window's Apply, Discard and Default buttons, and its check for unapplied changes, so they
    /// cover held edits. Each patch that cannot be installed is one ERROR line and leaves the others in place.
    /// </summary>
    public static void InstallButtons()
    {
        Harmony harmony = new("TorpediaML");
        Patch(harmony, () => AccessTools.PropertyGetter("Torpedia.Ui.SettingsUi:HasPendingChanges"), "HasPendingChanges", nameof(AfterHasPendingChanges), prefix: false);
        Patch(harmony, () => AccessTools.Method("Torpedia.Ui.SettingsUi:ApplyChanges"), "ApplyChanges", nameof(BeforeApplyChanges), prefix: true);
        Patch(harmony, () => AccessTools.Method("Torpedia.Ui.SettingsUi:DiscardChanges"), "DiscardChanges", nameof(AfterDiscardChanges), prefix: false);
        Patch(harmony, () => AccessTools.Method("Torpedia.Ui.SettingsUi:ResetTabToDefault"), "ResetTabToDefault", nameof(BeforeResetTabToDefault), prefix: true);
        Patch(harmony, () => AccessTools.Method("Torpedia.Ui.SettingsUi:Prepare"), "Prepare", nameof(AfterDiscardChanges), prefix: false);
    }

    private static void Patch(Harmony harmony, Func<MethodInfo?> find, string member, string patch, bool prefix)
    {
        try
        {
            HarmonyMethod method = new(typeof(ModSettingsTabs), patch);
            harmony.Patch(
                find() ?? throw new MissingMethodException($"Torpedia.Ui.SettingsUi.{member} was not found."),
                prefix: prefix ? method : null,
                postfix: prefix ? null : method);
        }
        catch (Exception e)
        {
            LogFile.Error($"the Settings window's {member} does not cover mod settings: " + e.Message);
        }
    }

    // The game's footer enables Apply and shows Discard from this, and asks before closing the window when it is true.
    // The game reads it each frame the footer is drawn and when the window closes, before Apply can be pressed.
    private static void AfterHasPendingChanges(ref bool __result)
    {
        _gamePending = __result;
        __result |= SettingsManager.HasHeld;
    }

    // The game's apply also re-applies the display mode and resolution, so it runs only when one of its own settings
    // changed.
    private static bool BeforeApplyChanges()
    {
        SettingsManager.ApplyHeld();
        return _gamePending;
    }

    // Also after Prepare: opening the window drops the game's unapplied edits, and the window can close without asking.
    private static void AfterDiscardChanges() => SettingsManager.DiscardHeld();

    // Default acts on the selected tab only. The game's code knows nothing of the two tabs, so it is skipped for them.
    private static bool BeforeResetTabToDefault(int tab)
    {
        if (tab == _firstKey)
        {
            SettingsManager.Sections[0].HoldDefaults();
            return false;
        }
        if (tab == _firstKey + 1)
        {
            _mods?.Find(mod => mod.ModId == _selectedMod)?.HoldDefaults();
            return false;
        }
        return true;
    }

    // The game draws the content of a tab it knows after this call and nothing for any other, so the content of the two
    // tabs is drawn here, inside the Settings pane.
    private static bool BeforeTabs(ImString id, ref int selected, ReadOnlySpan<TabEntry> tabs, bool enabled, TabSizing sizing, ref bool __result)
    {
        if (_inside || _failed || !id.AsSpan().SequenceEqual("Settings.Tabs"u8))
        {
            return true;
        }
        try
        {
            __result = Draw(id, ref selected, tabs, enabled, sizing);
        }
        catch (Exception e)
        {
            _failed = true;
            LogFile.Error("the TorpediaML and Mod settings tabs are no longer drawn: " + e);
            if (selected >= _firstKey)
            {
                selected = 0;
            }
        }
        return false;
    }

    // Separate so that a game whose UI types have changed fails here, inside the caller's try, and not when the caller is
    // compiled.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Draw(ImString id, ref int selected, ReadOnlySpan<TabEntry> tabs, bool enabled, TabSizing sizing)
    {
        int first = 0;
        foreach (TabEntry tab in tabs)
        {
            first = Math.Max(first, tab.Key + 1);
        }
        _firstKey = first;
        if (_tabs?.Length != tabs.Length + 2)
        {
            _tabs = new TabEntry[tabs.Length + 2];
        }
        tabs.CopyTo(_tabs);
        _tabs[^2] = new TabEntry(first, "TorpediaML");
        _tabs[^1] = new TabEntry(first + 1, "Mod settings");
        bool changed;
        _inside = true;
        try
        {
            changed = TabWidgets.Tabs(id, ref selected, _tabs, enabled, sizing);
        }
        finally
        {
            _inside = false;
        }
        if (selected == first)
        {
            PanelWidgets.BeginScrollRegion("TorpediaML.Settings", ImGui.GetContentRegionAvail());
            DrawSection(SettingsManager.Sections[0]);
            PanelWidgets.EndScrollRegion();
        }
        else if (selected == first + 1)
        {
            DrawMods();
        }
        return changed;
    }

    private static void DrawMods()
    {
        IReadOnlyList<ModSettings> sections = SettingsManager.Sections;
        int count = 0;
        for (int i = 1; i < sections.Count; i++)
        {
            count += sections[i].Visible.Count > 0 ? 1 : 0;
        }
        // Sections and their settings are only ever added, so a different count is the only way the list changes.
        if (_mods?.Count != count)
        {
            _mods = [];
            for (int i = 1; i < sections.Count; i++)
            {
                if (sections[i].Visible.Count > 0)
                {
                    _mods.Add(sections[i]);
                }
            }
            _mods.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
        }
        if (_mods.Count == 0)
        {
            TextWidgets.TextDim("No mod has settings.");
            return;
        }
        ModSettings selected = _mods.Find(mod => mod.ModId == _selectedMod) ?? _mods[0];
        _selectedMod = selected.ModId;
        _modSearch ??= new TableSearch();
        // The game's searchable drop-down: it draws the search box and keeps the query; the rows are filtered here.
        if (InputWidgets.BeginCombo("TorpediaML.Mod", selected.Name, ImGui.GetContentRegionAvail().X, search: _modSearch))
        {
            int shown = 0;
            foreach (ModSettings mod in _mods)
            {
                if (_modSearch.Matches(mod.Name))
                {
                    shown++;
                    // Enter picks the first row shown, as in the game's own searchable lists.
                    if (TableWidgets.ListRow(mod.ModId, mod.Name, mod == selected) | _modSearch.TakeEnter())
                    {
                        _selectedMod = mod.ModId;
                    }
                }
            }
            if (shown == 0)
            {
                TextWidgets.TextDim("No mod matches.");
            }
            InputWidgets.EndCombo();
        }
        PanelWidgets.BeginScrollRegion("TorpediaML.ModSettings", ImGui.GetContentRegionAvail());
        DrawSection(_mods.Find(mod => mod.ModId == _selectedMod) ?? selected);
        PanelWidgets.EndScrollRegion();
    }

    private static void DrawSection(ModSettings section)
    {
        if (section.Visible.Count > 0 && PanelWidgets.BeginPanel(section.ModId, section.Name, 0f, true, RowLayout.Bare))
        {
            ImGuiHelper.BeginColumns("columns", 2, LabelShare(section));
            foreach (IHeldSetting setting in section.Visible)
            {
                DrawRow(setting);
            }
            PanelWidgets.EndPanel();
        }
    }

    // The share of the panel's width for the label column: the game's third, widened to fit the longest label, up to
    // three fifths so the controls keep room.
    private static float LabelShare(ModSettings section)
    {
        float longest = 0f;
        foreach (string label in section.Labels)
        {
            longest = MathF.Max(longest, TextWidgets.MeasureText(label, TextStyle.Body, 0f, false).X);
        }
        float room = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        return Math.Clamp((longest + (16f * UiMetrics.UiScale)) / room, 0.33f, 0.6f);
    }

    // Each widget draws the held edit, or the applied value when none is held, with the game's changed colour on its
    // label while an edit is held.
    private static void DrawRow(IHeldSetting setting)
    {
        switch (setting)
        {
            case ModSetting<bool> toggle:
                bool on = toggle.Shown;
                if (CheckboxWidgets.Checkbox(toggle.Key, toggle.Label!, ref on, RowLayout.Columns, toggle.Held))
                {
                    // Turning a preview option on is held only once the player accepts the warning.
                    if (on && !toggle.Value && (toggle == SettingsManager.PreviewUpdates || toggle == SettingsManager.PreviewModUpdates))
                    {
                        PreviewPopup.Open(() => toggle.Hold(true));
                    }
                    else
                    {
                        toggle.Hold(on);
                    }
                }
                break;
            case ModSetting<int> whole:
                int number = whole.Shown;
                if (InputWidgets.Slider(whole.Key, whole.Label!, ref number, whole.Min, whole.Max, SliderCaption.Numeric("%d"), RowLayout.Columns, changed: whole.Held))
                {
                    whole.Hold(number);
                }
                break;
            case ModSetting<float> fraction:
                float amount = fraction.Shown;
                if (InputWidgets.Slider(fraction.Key, fraction.Label!, ref amount, fraction.Min, fraction.Max, SliderCaption.Numeric("%.2f"), RowLayout.Columns, changed: fraction.Held))
                {
                    fraction.Hold(amount);
                }
                break;
            case ModSetting<string> choice:
                string[] names = choice.Options!;
                _choices ??= [];
                if (!_choices.TryGetValue(choice, out ComboOptions<int>? options))
                {
                    options = new ComboOptions<int>(names.Length);
                    for (int i = 0; i < names.Length; i++)
                    {
                        options.Add(i, names[i]);
                    }
                    _choices.Add(choice, options);
                }
                int index = Array.IndexOf(names, choice.Shown);
                if (InputWidgets.Combo(choice.Key, choice.Label!, ref index, options, RowLayout.Columns, changed: choice.Held))
                {
                    choice.Hold(names[index]);
                }
                break;
        }
    }
}
