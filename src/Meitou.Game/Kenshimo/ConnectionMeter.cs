using System.Globalization;
using System.Numerics;
using Meitou.Data.Ui;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// How the link to the server is, at a glance: four bars and the round trip in milliseconds beside the top right shortcuts, during play, in both
/// interfaces. It says so when the server stops answering. A game with no server has none.
/// </summary>
sealed class ConnectionMeter(PlayerInterface player)
{
    /// <summary>
    /// The number of bars.
    /// </summary>
    const int Bars = 4;

    /// <summary>
    /// The seconds without an answer after which the server counts as silent: the client asks twice a second.
    /// </summary>
    const double SilentSeconds = 3;

    /// <summary>
    /// Sizes as shares of the plate's height: the space at its ends, a bar's width, the step from one to the next and the space before the text.
    /// </summary>
    const float Pad = 0.32f, BarWidth = 0.13f, BarStep = 0.21f, Gap = 0.16f;

    /// <summary>
    /// The text's font.
    /// </summary>
    const string Font = "Kenshi_StandardFont_Medium";

    /// <summary>
    /// The plate, and a bar that is not lit.
    /// </summary>
    static readonly Vector4 Plate = new(0.055f, 0.05f, 0.045f, 0.72f), Unlit = new(1, 1, 1, 0.14f);

    /// <summary>
    /// The lit bars of a good, a fair and a bad link.
    /// </summary>
    static readonly Vector4 Good = new(0.60f, 0.74f, 0.42f, 1), Fair = new(0.87f, 0.68f, 0.30f, 1), Bad = new(0.86f, 0.33f, 0.24f, 1);

    /// <summary>
    /// The player wants it (Interface settings).
    /// </summary>
    internal bool Shown { get; set; } = true;

    /// <summary>
    /// Adds the meter to <paramref name="controls"/>, after the shortcuts it stands beside.
    /// </summary>
    internal void Add(List<UiControl> controls)
    {
        if (!Shown || player.TitleOpen || player.CharacterEditor.EditorOpen || player.ModalOpen) return;
        if (player.Session.RoundTripSeconds is not { } roundTrip) return;

        bool silent = player.Session.ServerQuietSeconds >= SilentSeconds;
        string text = silent
            ? Loc.Tr("No answer")
            : string.Create(CultureInfo.InvariantCulture, $"{roundTrip * 1000:0} ms");
        var (lit, colour) = silent ? (0, Bad) : Rate(roundTrip * 1000);

        float height = player.FeedbackPanel.PlaceBeside(controls, 0).Height;
        float bars = (Bars * BarStep + Gap) * height;
        var box = player.FeedbackPanel.PlaceBeside(controls, MathF.Ceiling(bars + TextWidth(text, height) + 2 * Pad * height));
        controls.Add(new("connection-meter", "Widget", box, "", "", "", true, new Dictionary<string, string>(), Plate, Pickable: false));
        AddBars(controls, box, lit, colour);
        AddText(controls, box with { X = box.X + Pad * height + bars, Width = box.Width - 2 * Pad * height - bars }, text, silent ? Bad : null);
    }

    /// <summary>
    /// The bars a round trip of <paramref name="milliseconds"/> lights, and their colour.
    /// </summary>
    static (int Lit, Vector4 Colour) Rate(double milliseconds) => milliseconds switch
    {
        <= 80 => (4, Good),
        <= 150 => (3, Good),
        <= 250 => (2, Fair),
        _ => (1, Bad),
    };

    /// <summary>
    /// The width <paramref name="text"/> takes, never less than three digits', so that the plate keeps still while the delay changes.
    /// </summary>
    float TextWidth(string text, float height)
    {
        if (!player.CanMeasureUiText) return 2 * height;

        float Measure(string words) => player.MeasureUiText(Font, words, 0, player.StandardPixels)?.Width ?? 2 * height;
        return MathF.Max(Measure(text), Measure("000 ms"));
    }

    /// <summary>
    /// The bars at the left of <paramref name="box"/>, each taller than the one before, the first <paramref name="lit"/> in
    /// <paramref name="colour"/>.
    /// </summary>
    static void AddBars(List<UiControl> controls, UiRect box, int lit, Vector4 colour)
    {
        float floor = box.Y + box.Height * 0.74f;
        for (int i = 0; i < Bars; i++)
        {
            float tall = box.Height * (0.16f + 0.11f * i);
            var bar = new UiRect(MathF.Round(box.X + box.Height * (Pad + BarStep * i)), MathF.Round(floor - tall), MathF.Round(BarWidth * box.Height),
                MathF.Round(tall));
            controls.Add(new("connection-meter-bar" + i.ToString(CultureInfo.InvariantCulture), "Widget", bar, "", "", "", true,
                new Dictionary<string, string>(), i < lit ? colour : Unlit, Pickable: false));
        }
    }

    /// <summary>
    /// The delay in <paramref name="box"/>, or that the server is silent, in <paramref name="colour"/> when it has one.
    /// </summary>
    static void AddText(List<UiControl> controls, UiRect box, string text, Vector4? colour)
    {
        var ink = colour ?? new Vector4(0.86f, 0.82f, 0.74f, 1);
        var style = new Dictionary<string, string>
        {
            ["FontName"] = Font,
            ["TextAlign"] = "Right VCenter",
            ["TextShadow"] = "true",
            ["TextColour"] = FormattableString.Invariant($"{ink.X} {ink.Y} {ink.Z}"),
        };
        controls.Add(new("connection-meter-text", "TextBox", box, text, "", "", true, style, Vector4.Zero, Pickable: false));
    }
}
