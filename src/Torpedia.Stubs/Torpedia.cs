using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;

namespace Torpedia
{
    /// <summary>
    /// A UI string the game can translate.
    /// </summary>
    public class GameString
    {
        private GameString() => throw null!;

        public static GameString GetOrCreate(string keyString, string baseString) => throw null!;
    }
}

namespace Torpedia.Ui
{
    public enum Align : byte
    {
        Start,
        Centre,
        End,
    }

    public enum ReadingFace : byte
    {
        Body,
    }

    public enum TextColourId : byte
    {
        Body,
    }

    /// <summary>
    /// A modal in the game's popup queue. Only the first active popup in the queue is drawn.
    /// </summary>
    public abstract class Popup
    {
        public bool Active;

        protected Popup(string title) => throw null!;

        protected float BodyWidth => throw null!;

        protected virtual bool ReadingBody => throw null!;

        protected virtual GameString[] FooterLabels => throw null!;

        public static void Push(Popup popup) => throw null!;

        protected virtual float2 MeasureBody(float textRoom) => throw null!;

        protected float TextBlock(Align align) => throw null!;

        protected abstract void DrawContent();

        protected virtual void OnFooterClicked(int index) => throw null!;
    }

    public enum RowLayout : byte
    {
        Bare,
        Inline,
        Columns,
    }

    /// <summary>
    /// The text drawn on a slider, as a printf-style format of its value.
    /// </summary>
    public readonly ref struct SliderCaption
    {
        public static SliderCaption Numeric(ImString format) => throw null!;
    }

    /// <summary>
    /// The values and names a drop-down list offers.
    /// </summary>
    public sealed class ComboOptions<T>
        where T : struct, IEquatable<T>
    {
        public ComboOptions(int capacity) => throw null!;

        public void Add(T value, string name) => throw null!;
    }

    public static class CheckboxWidgets
    {
        public static bool Checkbox(ImString id, ImString label, ref bool on, RowLayout layout = RowLayout.Inline, bool changed = false, bool enabled = true) => throw null!;
    }

    /// <summary>
    /// The query of a searchable list.
    /// </summary>
    public sealed class TableSearch
    {
        public TableSearch(int capacity = 64) => throw null!;

        public bool TakeEnter() => throw null!;

        public bool Matches(ReadOnlySpan<char> text) => throw null!;
    }

    public static class TableWidgets
    {
        public static bool ListRow(ImString id, ImString label, bool selected, ImGuiSelectableFlags flags = ImGuiSelectableFlags.None, bool enabled = true) => throw null!;
    }

    public static class InputWidgets
    {
        public static bool BeginCombo(ImString id, ImString preview, float width = 0f, bool changed = false, bool enabled = true, float popupWidth = 0f, TableSearch? search = null, bool hint = false) => throw null!;

        public static void EndCombo() => throw null!;

        public static bool Slider(ImString id, ImString label, ref int value, int min, int max, in SliderCaption caption, RowLayout layout = RowLayout.Columns, float width = 0f, bool changed = false, bool enabled = true) => throw null!;

        public static bool Slider(ImString id, ImString label, ref float value, float min, float max, in SliderCaption caption, RowLayout layout = RowLayout.Columns, float width = 0f, bool changed = false, bool enabled = true) => throw null!;

        public static bool Combo<T>(ImString id, ImString label, ref T value, ComboOptions<T> options, RowLayout layout = RowLayout.Columns, float width = 0f, ImString unlistedName = default(ImString), bool changed = false, bool enabled = true)
            where T : struct, IEquatable<T> => throw null!;
    }

    public readonly record struct TabEntry(int Key, string Label);

    public enum TabSizing
    {
        Fit,
        Fill,
    }

    public static class TabWidgets
    {
        public static bool Tabs(ImString id, ref int selected, ReadOnlySpan<TabEntry> tabs, bool enabled = true, TabSizing sizing = TabSizing.Fit) => throw null!;
    }

    public static class PanelWidgets
    {
        public static bool BeginPanel(ImString id, ImString title, float width = 0f, bool border = true, RowLayout bodyLayout = RowLayout.Bare, bool collapsible = false, bool defaultOpen = true) => throw null!;

        public static void EndPanel() => throw null!;

        public static bool BeginScrollRegion(ImString id, float2 size, bool border = false, bool horizontal = false, float margin = 0f, float rightMargin = -1f) => throw null!;

        public static void EndScrollRegion() => throw null!;
    }

    public static class TextWidgets
    {
        public static void Text(ImString text, float width = 0f, bool wrap = false, Align align = Align.Start) => throw null!;

        public static void TextDim(ImString text, float width = 0f, bool wrap = false, Align align = Align.Start) => throw null!;

        public static void Reading(ImString text, TextColourId meaning = TextColourId.Body, float width = 0f, ReadingFace face = ReadingFace.Body, Align align = Align.Start) => throw null!;

        public static float2 MeasureReading(ImString text, float width, ReadingFace face = ReadingFace.Body) => throw null!;

        public static float2 MeasureText(ImString text, TextStyle style, float width, bool wrap) => throw null!;
    }

    public enum TextStyle : byte
    {
        Title,
        Label,
        Control,
        Body,
    }

    public static class ImGuiHelper
    {
        public static void BeginColumns(ImString id, int count, params ReadOnlySpan<float> columnWidths) => throw null!;
    }

    public static class UiMetrics
    {
        public static float UiScale => throw null!;
    }
}
