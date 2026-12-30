using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game.Ui.Kit;
using Meitou.Localisation;
using Meitou.Simulation.Player;

namespace Meitou.Game.Ui.Hud;

/// <summary>
/// The store the server runs for the player (<see cref="SeatStore"/>), inside the overview's Market tab: a searchable list of what is for sale, carried
/// or put up on the left, and on the right the chosen item with the amount, a price the player writes and what it pays or gets. With
/// <paramref name="board"/> it is the player's board, in the Contracts tab: jobs to take, goods to ask for, and what the player has going.
/// </summary>
internal sealed class SeatStorePanel(bool board)
{
    #region State

    /// <summary>
    /// Base widget id for the panel's controls.
    /// </summary>
    const uint BaseId = 0x7B00u;

    /// <summary>
    /// Seconds between two <see cref="SeatStoreAction.Look"/>s while the panel shows.
    /// </summary>
    const double LookSeconds = 3;

    /// <summary>
    /// Which list shows; its rows are what the matching command acts on.
    /// </summary>
    SeatStoreAction _mode = SeatStoreAction.Buy;

    /// <summary>
    /// The chosen row's id, 0 none.
    /// </summary>
    long _chosen;

    /// <summary>
    /// The amount and unit price written for the chosen row.
    /// </summary>
    int _count = 1, _price;

    /// <summary>
    /// The number field being written, 0 none.
    /// </summary>
    ulong _editing;

    string _search = "";

    long _looked;

    /// <summary>
    /// The store as the server sent it and as it shows.
    /// </summary>
    SeatStore? _offered, _shown;

    /// <summary>
    /// Whether the board's list of goods to ask for shows.
    /// </summary>
    bool Asking => board && _mode == SeatStoreAction.Sell;

    #endregion

    /// <summary>
    /// The server's store with its texts in the player's language, made again when the server sends another.
    /// </summary>
    internal SeatStore? Shown(SeatStore? store)
    {
        if (store is null || (ReferenceEquals(store, _offered) && ServerTexts.Of(store.Title) == _shown!.Title)) return store is null ? null : _shown;

        _offered = store;
        static SeatStoreRow[] Rows(IReadOnlyList<SeatStoreRow> rows) => [.. rows.Select(r => r with
        {
            Name = ServerTexts.Of(r.Name), Note = ServerTexts.Of(r.Note), Kind = ServerTexts.Of(r.Kind), About = ServerTexts.Of(r.About),
            Button = ServerTexts.Of(r.Button), Item = r.Item is { } item ? item with { Name = ServerTexts.Of(item.Name) } : null,
        })];
        var carried = Rows(store.Carried);
        return _shown = store with
        {
            Title = ServerTexts.Of(store.Title), Closed = ServerTexts.Of(store.Closed), Reply = ServerTexts.Of(store.Reply),
            Goods = Rows(store.Goods), Carried = board ? [.. carried.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)] : carried,
            Mine = Rows(store.Mine),
        };
    }

    /// <summary>
    /// Draws the store inside <paramref name="r"/> and keeps telling the server the player looks at it.
    /// </summary>
    internal void Draw(KitCanvas canvas, PlayerInterface player, SeatStore store, UiRect r, float s)
    {
        if (_looked == 0 || Stopwatch.GetElapsedTime(_looked).TotalSeconds >= LookSeconds)
        {
            _looked = Stopwatch.GetTimestamp();
            Say(player, store, SeatStoreAction.Look, 0, 0, 0);
        }

        float gap = 12f * s, barH = 30f * s;
        DrawBar(canvas, player, store, new(r.X, r.Y, r.Width, barH), s);
        float top = r.Y + barH + 8f * s;
        if (store.Closed.Length > 0)
        {
            float px = 13f * s;
            canvas.Renderer.DrawText(canvas.Renderer.FitText(store.Closed, r.Width, px), r.X + 2f * s, top, px, canvas.Tokens.BrassLight);
            top += 26f * s;
        }

        float h = MathF.Max(60f * s, r.Y + r.Height - top);
        float detailW = MathF.Round(Math.Clamp(r.Width * 0.36f, 300f * s, 400f * s));
        var rows = Rows(store);
        var chosen = rows.FirstOrDefault(x => x.Id == _chosen);
        DrawList(canvas, player, store, rows, new(r.X, top, r.Width - detailW - gap, h), s);
        DrawDetail(canvas, player, store, chosen, new(r.X + r.Width - detailW, top, detailW, h), s);
    }

    #region List

    /// <summary>
    /// The mode's rows.
    /// </summary>
    IReadOnlyList<SeatStoreRow> Rows(SeatStore store) => _mode switch
    {
        SeatStoreAction.Sell => store.Carried,
        SeatStoreAction.TakeBack => store.Mine,
        _ => store.Goods,
    };

    /// <summary>
    /// The three lists' buttons, the player's money and the search box.
    /// </summary>
    void DrawBar(KitCanvas canvas, PlayerInterface player, SeatStore store, UiRect r, float s)
    {
        string mine = board ? Loc.Tr("My contracts") : Loc.Tr("My sales");
        (SeatStoreAction Mode, string Label)[] modes =
        [
            (SeatStoreAction.Buy, board ? Loc.Tr("Contracts") : Loc.Tr("Buy")),
            (SeatStoreAction.Sell, board ? Loc.Tr("Ask for goods") : Loc.Tr("Sell")),
            (SeatStoreAction.TakeBack, mine + (store.Mine.Count > 0 ? $" ({store.Mine.Count})" : "")),
        ];
        float w = (board ? 158f : 130f) * s, x = r.X;
        for (int i = 0; i < modes.Length; i++, x += w + 6f * s)
        {
            if (canvas.ForgedButton(KitMotion.Id(BaseId + 1u, i), new(x, r.Y, w, r.Height), modes[i].Label, selected: _mode == modes[i].Mode))
                (_mode, _chosen) = (modes[i].Mode, 0);
        }

        float searchW = 230f * s;
        var searchR = new UiRect(r.X + r.Width - searchW, r.Y + 1f * s, searchW, r.Height - 2f * s);
        _search = MeitouPanelHelpers.DrawSearchBox(canvas, KitMotion.Id(BaseId + 2u), KitMotion.Id(BaseId + 3u), searchR, _search,
            Loc.Tr("Search items..."), s);
        canvas.DrawRightText(Loc.Tr("You have {1,num} cats", player.Viewer.Money), new(x, r.Y, MathF.Max(10f, searchR.X - x - 14f * s), r.Height), 13f * s,
            canvas.Tokens.Good);
    }

    /// <summary>
    /// The scrolling list; a click on a row chooses it.
    /// </summary>
    void DrawList(KitCanvas canvas, PlayerInterface player, SeatStore store, IReadOnlyList<SeatStoreRow> all, UiRect r, float s)
    {
        MeitouPanelHelpers.DrawWarmWell(canvas, r, 4f);
        string needle = _search.Trim();
        List<SeatStoreRow> rows = [.. all.Where(x => needle.Length == 0 || x.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || x.Kind.Contains(needle, StringComparison.OrdinalIgnoreCase))];
        float pad = 8f * s, rowH = 38f * s;
        var inner = new UiRect(r.X + pad, r.Y + pad, r.Width - pad * 2f - 10f * s, MathF.Max(10f, r.Height - pad * 2f));
        if (rows.Count == 0)
        {
            string empty = needle.Length > 0 && all.Count > 0 ? Loc.Tr("No matching items.") : Empty(store);
            canvas.Renderer.DrawText(canvas.Renderer.FitText(empty, inner.Width, 12.5f * s), inner.X + 4f * s, inner.Y + 8f * s, 12.5f * s, canvas.Tokens.GreyedBright);
            return;
        }

        float contentH = rows.Count * rowH;
        ulong scrollId = KitMotion.Id(BaseId + 4u, (int)_mode);
        float scroll = canvas.Input.Scroll(scrollId, r, contentH, viewHeight: inner.Height, barPadY: 5f * s, barHitW: 14f * s);
        canvas.Renderer.PushClip(inner);
        for (int i = 0; i < rows.Count; i++)
        {
            var rowR = new UiRect(inner.X, inner.Y - scroll + i * rowH, inner.Width, rowH);
            if (rowR.Y + rowH < inner.Y || rowR.Y > inner.Y + inner.Height) continue;

            DrawRow(canvas, player, rows[i], rowR, i, inner, s);
        }

        canvas.Renderer.PopClip();
        canvas.Scrollbar(scrollId, r, contentH, inner.Height, insetRight: 4f, padY: 5f);
    }

    /// <summary>
    /// What the mode's list says when it has nothing.
    /// </summary>
    string Empty(SeatStore store) => _mode switch
    {
        SeatStoreAction.TakeBack when board => Loc.Tr("You have taken no contracts."),
        _ when board => store.Closed.Length > 0 ? "" : Loc.Tr("No contracts right now."),   // elsewhere the line above says where to go
        SeatStoreAction.Sell => Loc.Tr("You carry nothing you can sell. What you wear and stolen goods do not count."),
        SeatStoreAction.TakeBack => Loc.Tr("You have nothing for sale."),
        _ => Loc.Tr("Nothing for sale."),
    };

    /// <summary>
    /// One row: icon (or its kind, when it has one), name, units, remark and price.
    /// </summary>
    void DrawRow(KitCanvas canvas, PlayerInterface player, SeatStoreRow row, UiRect rowR, int index, UiRect view, float s)
    {
        if (row.Id == _chosen) canvas.Renderer.Rect(rowR, canvas.Tokens.Brass with { W = 0.22f }, 3f * s, canvas.Tokens.BrassLight with { W = 0.6f }, 1f);
        else if ((index & 1) == 1) canvas.Renderer.Rect(rowR, new Vector4(1f, 1f, 1f, 0.025f), 2f);

        // only what shows takes a click: a row half scrolled out must not take one meant for the bar above
        float y0 = MathF.Max(rowR.Y, view.Y), y1 = MathF.Min(rowR.Y + rowR.Height, view.Y + view.Height);
        var hit = new UiRect(rowR.X, y0, rowR.Width, MathF.Max(0f, y1 - y0));
        var (hovered, _, clicked, _, _) = canvas.Input.Interact(KitMotion.Id(BaseId + 0x1000u, (int)(row.Id % int.MaxValue)), hit, focusable: true);
        if (hovered && row.Id != _chosen) canvas.Renderer.Rect(rowR, canvas.Tokens.Main with { W = 0.07f }, 3f * s);
        if (clicked) (_chosen, _count, _price) = (row.Id, _mode == SeatStoreAction.TakeBack ? row.Count : 1, row.Price);

        float icon = 28f * s, px = 13f * s;
        float x = rowR.X + icon + 14f * s;
        if (row.Kind.Length == 0) DrawIcon(canvas, player, row, new(rowR.X + 4f * s, rowR.Y + (rowR.Height - icon) * 0.5f, icon, icon), s);
        else x = DrawKind(canvas, row.Kind, new(rowR.X + 4f * s, rowR.Y + (rowR.Height - 20f * s) * 0.5f, 78f * s, 20f * s), s) + 12f * s;
        float ty = rowR.Y + (rowR.Height - canvas.Renderer.LineHeight(px)) * 0.5f;
        string price = Loc.Tr("{1,num} cats", row.Price);
        float priceW = canvas.Renderer.MeasureText(price, px), priceX = rowR.X + rowR.Width - 6f * s - priceW;
        canvas.Renderer.DrawText(price, priceX, ty, px, canvas.Tokens.Good);
        float right = priceX - 14f * s;
        if (row.Note.Length > 0)
        {
            float notePx = 11f * s, noteW = canvas.Renderer.MeasureText(row.Note, notePx);
            right -= noteW;
            canvas.Renderer.DrawText(row.Note, right, rowR.Y + (rowR.Height - canvas.Renderer.LineHeight(notePx)) * 0.5f, notePx, canvas.Tokens.GreyedBright);
            right -= 12f * s;
        }

        string name = row.Count > 1 && !Asking ? $"{row.Name}  x{row.Count}" : row.Name;
        canvas.Renderer.DrawText(canvas.Renderer.FitText(name, MathF.Max(20f, right - x), px), x, ty, px, NameColour(canvas, row));
        canvas.Input.SetItemTooltip(hit, row.Name, row.Item);
    }

    /// <summary>
    /// A row's kind as a small plate; returns its right edge.
    /// </summary>
    static float DrawKind(KitCanvas canvas, string kind, UiRect box, float s)
    {
        float px = 10.5f * s;
        canvas.Renderer.Rect(box, canvas.Tokens.Brass with { W = 0.16f }, 3f * s, canvas.Tokens.BrassLight with { W = 0.4f }, 1f);
        canvas.DrawCenteredText(canvas.Renderer.FitText(kind, box.Width - 8f * s, px), box, px, canvas.Tokens.BrassLight);
        return box.X + box.Width;
    }

    static Vector4 NameColour(KitCanvas canvas, SeatStoreRow row) => row.Grade >= 0 ? MeitouInventoryWindows.ItemQualityColour(row.Grade) : canvas.Tokens.Main;

    static void DrawIcon(KitCanvas canvas, PlayerInterface player, SeatStoreRow row, UiRect box, float s)
    {
        if (row.Item is not { } item) return;

        canvas.Well(box, 2f);
        MeitouPanelHelpers.TryDrawItemIcon(canvas, player, item.Record, item.Material, item.Colour, box, radius: 2f);
    }

    #endregion

    #region Detail

    /// <summary>
    /// The chosen item with what the player writes and the button that does it.
    /// </summary>
    void DrawDetail(KitCanvas canvas, PlayerInterface player, SeatStore store, SeatStoreRow? row, UiRect r, float s)
    {
        MeitouPanelHelpers.DrawWarmWell(canvas, r, 4f);
        float pad = 14f * s, x = r.X + pad, w = r.Width - pad * 2f, y = r.Y + pad;
        if (store.Reply.Length > 0)
        {
            float px2 = 12.5f * s, ry = r.Y + r.Height - pad;
            var lines = canvas.Renderer.WrapText(store.Reply, w, px2);
            for (int i = lines.Count - 1; i >= 0; i--)
                canvas.Renderer.DrawText(lines[i], x, ry -= canvas.Renderer.LineHeight(px2), px2, canvas.Tokens.BrassLight);
        }

        if (row is null)
        {
            string choose = board ? Loc.Tr("Choose one from the list") : Loc.Tr("Choose an item from the list");
            canvas.DrawCenteredText(choose, new(r.X, r.Y, r.Width, 80f * s), 12.5f * s, canvas.Tokens.GreyedBright);
            return;
        }

        y = DrawHead(canvas, player, row, x, y, w, s);
        y = DrawAmount(canvas, row, x, y, w, s);
        var (button, why) = DrawSums(canvas, player, store, row, x, ref y, w, s);
        if (store.Closed.Length > 0) why = store.Closed;
        y += 8f * s;
        if (canvas.ForgedButton(KitMotion.Id(BaseId + 8u), new(x, y, w, 36f * s), button, disabled: why.Length > 0 || !row.Open, fontSize: 13f))
        {
            Say(player, store, _mode, row.Id, _count, _price);
            if (_count == row.Count && !board) _chosen = 0;   // on a board a row can ask twice, and goes by itself
            _count = 1;
        }

        if (why.Length > 0)
            canvas.Renderer.DrawText(canvas.Renderer.FitText(why, w, 11.5f * s), x, y + 42f * s, 11.5f * s, canvas.Tokens.BadBright);
    }

    /// <summary>
    /// The chosen row's icon or kind, name, price and what there is to read about it; returns where the next thing goes.
    /// </summary>
    float DrawHead(KitCanvas canvas, PlayerInterface player, SeatStoreRow row, float x, float y, float w, float s)
    {
        float icon = row.Item is null ? 0f : 60f * s, gap = row.Item is null ? 0f : 12f * s, px = 15f * s, px2 = 12.5f * s;
        DrawIcon(canvas, player, row, new(x, y, icon, icon), s);
        canvas.Renderer.DrawText(canvas.Renderer.FitText(row.Name, w - icon - gap, px), x + icon + gap, y + 6f * s, px, NameColour(canvas, row));
        string about = _mode switch
        {
            SeatStoreAction.Sell => Loc.Tr("Worth {1,num} cats", row.Price),
            _ => row.Count > 1 ? Loc.Tr("{1,num} cats each", row.Price) : Loc.Tr("{1,num} cats", row.Price),
        };
        canvas.Renderer.DrawText(about, x + icon + gap, y + 32f * s, px2, canvas.Tokens.Good);
        if (row.Item is not null) canvas.Input.SetItemTooltip(new(x, y, w, icon), row.Name, row.Item);
        y += 60f * s + (row.Item is null ? 0f : 16f * s);
        if (row.About.Length == 0) return y;

        foreach (string line in canvas.Renderer.WrapText(row.About, w, px2))
        {
            canvas.Renderer.DrawText(line, x, y, px2, canvas.Tokens.Main);
            y += canvas.Renderer.LineHeight(px2) + 1f * s;
        }

        return y + 12f * s;
    }

    /// <summary>
    /// The amount and, for goods put up or asked for, the price the player writes. What the player has on a board is acted on whole.
    /// </summary>
    float DrawAmount(KitCanvas canvas, SeatStoreRow row, float x, float y, float w, float s)
    {
        float line = 30f * s;
        _count = board && _mode == SeatStoreAction.TakeBack ? row.Count : Math.Clamp(_count, 1, row.Count);
        if (row.Count > 1 && !(board && _mode == SeatStoreAction.TakeBack))
        {
            float btn = Asking ? 0f : 80f * s;
            _count = NumberField(canvas, KitMotion.Id(BaseId + 5u), new(x, y, w - btn, line), Loc.Tr("Quantity"), _count, s);
            if (!Asking && canvas.ForgedButton(KitMotion.Id(BaseId + 6u), new(x + w - btn + 6f * s, y, btn - 6f * s, line), Loc.Tr("All") + $" ({row.Count})",
                fontSize: 11f, uppercase: false)) _count = row.Count;
            _count = Math.Clamp(_count, 1, row.Count);
            y += line + 10f * s;
        }

        if (_mode != SeatStoreAction.Sell) return y;

        _price = NumberField(canvas, KitMotion.Id(BaseId + 7u), new(x, y, w, line), Loc.Tr("Unit price"), _price, s);
        y += line + 4f * s;
        canvas.Renderer.DrawText(Loc.Tr("Minimum: {1,num} cats, its value in the game", row.Price), x, y, 11.5f * s,
            _price < row.Price ? canvas.Tokens.BadBright : canvas.Tokens.GreyedBright);
        return y + 26f * s;
    }

    /// <summary>
    /// What the action pays or gets, line by line; returns the button's text and why it cannot be pressed ("" it can).
    /// </summary>
    (string Button, string Why) DrawSums(KitCanvas canvas, PlayerInterface player, SeatStore store, SeatStoreRow row, float x, ref float y, float w, float s)
    {
        long total = (long)(_mode == SeatStoreAction.Sell ? _price : row.Price) * _count;
        long fee = (total * store.FeeBasisPoints + 9999) / 10000;
        List<(string Label, string Value, Vector4 Colour)> lines = [];
        string pays = Loc.Tr("{1,num} cats", total), why = "";
        string button = row.Button;
        switch (_mode)
        {
            case SeatStoreAction.Sell when board:
                lines.Add((Loc.Tr("Set aside now"), pays, canvas.Tokens.BrassLight));
                lines.Add((Loc.Tr("Back if nobody delivers"), Loc.Tr("{1,num} cats", total - fee), canvas.Tokens.Main));
                button = Loc.Tr("Post the order");
                why = store.Free <= 0 ? Loc.Tr("You cannot have more orders open.") : player.Viewer.Money < total ? Loc.Tr("You can't afford that.") : "";
                break;
            case SeatStoreAction.Sell:
                lines.Add((Loc.Tr("Total"), pays, canvas.Tokens.Main));
                lines.Add((Loc.Tr("Market fee"), "-" + Loc.Tr("{1,num} cats", fee), canvas.Tokens.BrassLight));
                lines.Add((Loc.Tr("You get"), Loc.Tr("{1,num} cats", total - fee), canvas.Tokens.Good));
                button = Loc.Tr("Put up for sale");
                why = store.Free <= 0 ? Loc.Tr("You cannot have more sales open.") : "";
                break;
            case SeatStoreAction.TakeBack:
                if (row.Note.Length > 0) lines.Add((row.Note, "", canvas.Tokens.Main));
                if (button.Length == 0) button = Loc.Tr("Take back");
                why = row.Open ? "" : Loc.Tr("Take it back in the town where it is.");
                break;
            case SeatStoreAction.Buy when board:
                if (row.Note.Length > 0) lines.Add((row.Note, "", canvas.Tokens.Main));
                lines.Add((Loc.Tr("You get"), pays, canvas.Tokens.Good));
                if (button.Length == 0) button = Loc.Tr("Accept");
                break;
            default:
                lines.Add((Loc.Tr("Total"), pays, canvas.Tokens.Good));
                button = Loc.Tr("Buy");
                why = player.Viewer.Money < total ? Loc.Tr("You can't afford that.") : "";
                break;
        }

        if (_mode == SeatStoreAction.Sell && why.Length == 0 && _price < row.Price) why = Loc.Tr("The price is below the minimum.");
        foreach (var (label, value, colour) in lines)
        {
            MeitouPanelHelpers.DrawLabelValue(canvas, label, value, canvas.Tokens.Main, colour, x, w, y, 13f * s, s);
            y += 22f * s;
        }

        return (button, why);
    }

    /// <summary>
    /// A number the player writes: a click selects all of it, and what is being written counts at once (nothing or no number: 0).
    /// </summary>
    int NumberField(KitCanvas canvas, ulong id, UiRect r, string label, int value, float s)
    {
        float px = 11.5f * s;
        float labelW = canvas.Renderer.DrawText(label, r.X, r.Y + (r.Height - canvas.Renderer.LineHeight(px)) * 0.5f, px, canvas.Tokens.GreyedBright);
        var field = new UiRect(r.X + labelW + 8f * s, r.Y + 1f * s, MathF.Max(50f * s, r.Width - labelW - 8f * s), r.Height - 2f * s);
        canvas.Well(field, 3f);
        var inner = new UiRect(field.X + 6f * s, field.Y, field.Width - 12f * s, field.Height);
        string? done = canvas.EditableLabel(id, inner, value.ToString(CultureInfo.InvariantCulture), canEdit: true, fontSize: 13f);
        bool editing = canvas.Input.EditingId == id;
        if (editing && _editing != id) canvas.Input.SelectEditWord(0);
        if (editing) _editing = id;
        else if (_editing == id) _editing = 0;

        return (editing ? canvas.Input.EditBuffer : done) is not { } text ? value
            : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int typed) ? typed : 0;
    }

    #endregion

    static void Say(PlayerInterface player, SeatStore store, SeatStoreAction action, long row, int count, int price) =>
        player.Say(new SeatStoreCommand(store.Command, action, row, count, price) { Tick = player.Session.CommandTick });
}
