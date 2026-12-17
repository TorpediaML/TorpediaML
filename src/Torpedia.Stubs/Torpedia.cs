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

    public static class PanelWidgets
    {
        public static bool BeginScrollRegion(ImString id, float2 size, bool border = false, bool horizontal = false, float margin = 0f, float rightMargin = -1f) => throw null!;

        public static void EndScrollRegion() => throw null!;
    }

    public static class TextWidgets
    {
        public static void Text(ImString text, float width = 0f, bool wrap = false, Align align = Align.Start) => throw null!;

        public static void Reading(ImString text, TextColourId meaning = TextColourId.Body, float width = 0f, ReadingFace face = ReadingFace.Body, Align align = Align.Start) => throw null!;

        public static float2 MeasureReading(ImString text, float width, ReadingFace face = ReadingFace.Body) => throw null!;
    }

    public static class UiMetrics
    {
        public static float UiScale => throw null!;
    }
}
