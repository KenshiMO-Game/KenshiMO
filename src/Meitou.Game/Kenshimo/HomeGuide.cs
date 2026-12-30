using Meitou.Data.Ui;
using Meitou.Game.Multiplayer;
using Meitou.Game.Ui.Hud;
using Meitou.Game.Ui.Kit;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// The home server's guide, in place of Meitou's Clans guide (<see cref="MotdPrompt"/>): one page with what is not as in Kenshi
/// (<see cref="HomeFile.Guide"/>). It opens the first time a player enters, and again with <c>/guia</c>.
/// </summary>
static class HomeGuide
{
    /// <summary>
    /// The window's logical size in the Meitou UI.
    /// </summary>
    internal const float Width = 1040, Height = 560;

    /// <summary>
    /// The cards side by side.
    /// </summary>
    const int Columns = 2;

    /// <summary>
    /// The gap between cards, a card's inner margin and the greeting's height, in logical pixels.
    /// </summary>
    const float Gap = 12, Pad = 14, GreetingHeight = 48;

    /// <summary>
    /// The window's caption.
    /// </summary>
    internal static string Caption => Loc.Tr("How KenshiMO works");

    /// <summary>
    /// What the window's foot says.
    /// </summary>
    internal static string Hint => Loc.Tr("Type /guia in the chat to read this again.");

    /// <summary>
    /// The line over the cards: the server's message when it has one (<paramref name="motd"/>), else a welcome.
    /// </summary>
    internal static string Greeting(string motd) =>
        motd.Length > 0 ? motd : Loc.Tr("Welcome to KenshiMO. The world is Kenshi's; these are the rules that change.");

    /// <summary>
    /// Draws the greeting and the cards in <paramref name="r"/>, at scale <paramref name="s"/>.
    /// </summary>
    internal static void Draw(KitCanvas canvas, HomeFile file, string motd, UiRect r, float s)
    {
        var greetingR = new UiRect(r.X, r.Y, r.Width, GreetingHeight * s);
        MeitouServerPlate.DrawWrapped(canvas, Greeting(motd), greetingR, 14.5f * s, canvas.Tokens.PaperLight, centred: true);

        var entries = file.Guide ?? [];
        int rows = Math.Max(1, (entries.Length + Columns - 1) / Columns);
        float gap = Gap * s, top = greetingR.Y + greetingR.Height + gap;
        float cardW = (r.Width - gap * (Columns - 1)) / Columns;
        float cardH = (r.Y + r.Height - top - gap * (rows - 1)) / rows;

        for (int i = 0; i < entries.Length; i++)
        {
            var cardR = new UiRect(r.X + i % Columns * (cardW + gap), top + i / Columns * (cardH + gap), cardW, cardH);
            DrawCard(canvas, entries[i], cardR, s);
        }
    }

    /// <summary>
    /// Draws one card: what it is about, and the rule.
    /// </summary>
    static void DrawCard(KitCanvas canvas, HomeTip entry, UiRect r, float s)
    {
        MeitouPanelHelpers.DrawWarmWell(canvas, r, 4f);

        float pad = Pad * s, titlePx = 16f * s, textPx = 13.5f * s;
        float titleH = canvas.Renderer.LineHeight(titlePx);
        canvas.Renderer.DrawText(Loc.Tr(entry.Title), r.X + pad, r.Y + pad * 0.8f, titlePx, canvas.Tokens.BrassLight);

        float top = r.Y + pad * 0.8f + titleH + 6f * s;
        var textR = new UiRect(r.X + pad, top, r.Width - pad * 2f, MathF.Max(10f, r.Y + r.Height - top - pad * 0.5f));
        MeitouServerPlate.DrawWrapped(canvas, Loc.Tr(entry.Text), textR, textPx, canvas.Tokens.Main);
    }

    /// <summary>
    /// Binds the Faithful UI's window (<see cref="MultiplayerLayouts.HomeGuide"/>).
    /// </summary>
    internal static void Bind(UiBindings b, HomeFile file, string motd)
    {
        b.Text["lbTitle"] = Title.FrontendScreens.UpperCaption(Caption);
        b.Text["MotdText"] = Greeting(motd);
        b.Text["GuideHint"] = Hint;

        var entries = file.Guide ?? [];
        for (int i = 0; i < entries.Length; i++)
        {
            b.Text["GuideTitle" + i] = Loc.Tr(entries[i].Title);
            b.Text["GuideText" + i] = Loc.Tr(entries[i].Text);
        }
    }
}
