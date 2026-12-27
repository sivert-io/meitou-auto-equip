using Meitou.Data.Ui;
using Meitou.Modding;
using Meitou.Simulation;

namespace Outfitter;

// People on the left, the chosen one's gear on the right: what they wear, what they'd get and where it is, and what to look for next
sealed class OutfitWindow(ModContext context)
{
    const string Id = "outfit";
    const float Width = 900, Height = 660;

    ulong _chosen;
    bool _open, _noWindow, _broken;
    long _asked;

    public void Register()
    {
        // OpenWindow finds the window under its plain name since Meitou 0.47, and under the long one before that. Only one of the two ever opens
        foreach (string name in new[] { Id, "mod:" + context.Id + ":" + Id })
            context.MeitouUi.AddPanel(name, new MeitouPanelOptions("Auto Equip", Width, Height), (_, canvas, rect) => DrawSafely(canvas, rect));
        ModMenu.Add(context, "outfit", 14, quick: false, (canvas, rect, _) =>
        {
            bool pressed = canvas.Button("outfit-pill", rect, "Auto Equip", selected: context.Interface.IsWindowOpen(Id), tooltip: "Give everyone the best gear you own");
            if (pressed) Toggle();
            return pressed;
        });
    }

    public void Toggle()
    {
        if (context.Interface.IsWindowOpen(Id)) context.Interface.CloseWindow(Id);
        else if (!context.Interface.OpenWindow(Id)) _noWindow = true;
    }

    // Only the classic interface can't show the window. Versions before 0.51 don't say which one is on
    string WhyNot() => typeof(MeitouUiApi).GetProperty("Active")?.GetValue(context.MeitouUi) is false
        ? "Auto Equip only works with the Meitou interface, not the classic one."
        : "Auto Equip can't open its window. Meitou's log.txt says why.";

    public void Frame(ModFrame frame)
    {
        if (_noWindow)
        {
            _noWindow = false;
            frame.Notify(WhyNot(), error: true);
        }
        bool open = context.Interface.IsWindowOpen(Id);
        if (open != _open)
        {
            _open = OutfitSystem.Wanted = open;
            _broken = false;        // opening it again tries again
            if (open) Send(new RefreshCommand { Tick = context.Tick });
            else OutfitSystem.Published = OutfitView.Empty;
        }
        // The simulation's own turns don't come while paused
        if (open && frame.Paused && Environment.TickCount64 - _asked > 2000) Send(new RefreshCommand { Tick = context.Tick });
    }

    void Send(SimCommand command)
    {
        _asked = Environment.TickCount64;
        context.Enqueue(command);
    }

    // The game keeps a window shut for good once drawing it fails, so a failure stays in here: it goes in the log and the window says so
    void DrawSafely(IMeitouCanvas c, UiRect r)
    {
        if (!_broken)
        {
            try
            {
                Draw(c, r);
                return;
            }
            catch (Exception e)
            {
                _broken = true;
                context.LogError("The window failed: " + e);
            }
        }
        float s = c.Scale;
        c.Text("Something went wrong. Close this and open it again.", r.X + 10 * s, r.Y + 30 * s, 12, c.Tokens.BadBright);
        c.Text("If it keeps happening, send me Meitou's log.txt.", r.X + 10 * s, r.Y + 50 * s, 12, c.Tokens.GreyedBright);
    }

    void Draw(IMeitouCanvas c, UiRect r)
    {
        var view = OutfitSystem.Published;
        float s = c.Scale, pad = 10 * s, x = r.X + pad, y = r.Y + pad * 0.5f, w = r.Width - 2 * pad, bottom = r.Y + r.Height - pad;
        var t = c.Tokens;
        if (view.People.Count == 0)
        {
            c.Text("Looking through your gear...", x, y, 12, t.GreyedBright);
            return;
        }

        int changes = view.People.Sum(p => p.Changes);
        var button = new UiRect(x, y, 190 * s, 30 * s);
        if (view.Left > 0)
        {
            if (c.Button("stop", button, "Stop", danger: true, tooltip: "Everyone keeps what they have on now")) Send(new GoCommand(0, false) { Tick = context.Tick });
            c.Text($"{view.Left} left to do", x + 202 * s, y + 8 * s, 12, t.Main);
        }
        else
        {
            if (c.Button("all", button, "Equip everyone", selected: changes > 0, disabled: changes == 0, tooltip: "They swap with each other and fetch the rest from your storage")) Send(new GoCommand(0, true) { Tick = context.Tick });
            c.Text(changes == 0 ? "Everyone already has the best you own" : changes == 1 ? "1 piece of gear to change" : $"{changes} pieces of gear to change", x + 202 * s, y + 8 * s, 12, changes == 0 ? t.GreyedBright : t.Main);
        }
        y += 40 * s;

        float leftW = w * 0.34f, gap = 10 * s;
        People(c, view, new UiRect(x, y, leftW, bottom - y));
        var person = view.People.FirstOrDefault(p => p.Id == _chosen) ?? view.People[0];
        _chosen = person.Id;
        Detail(c, view, person, new UiRect(x + leftW + gap, y, w - leftW - gap, bottom - y));
    }

    void People(IMeitouCanvas c, OutfitView view, UiRect r)
    {
        float s = c.Scale, rowH = 40 * s, gap = 4 * s;
        var t = c.Tokens;
        float content = view.People.Count * (rowH + gap) + gap, offset = c.BeginScrollWell("people", r, content);
        try
        {
            for (int i = 0; i < view.People.Count; i++)
            {
                var p = view.People[i];
                var row = new UiRect(r.X + 5 * s, r.Y + gap + i * (rowH + gap) - offset, r.Width - 20 * s, rowH);
                if (row.Y < r.Y - 1 || row.Y + rowH > r.Y + r.Height + 1) continue;     // the game's buttons ignore the well's clip, so only whole rows
                bool on = p.Id == _chosen;
                if (c.Button("person" + i, row, "", selected: on)) _chosen = p.Id;
                c.Text(Cut(p.Name, row.Width - 90 * s, s), row.X + 8 * s, row.Y + 5 * s, 13, on ? t.SelectedInk : t.Main);
                string right = p.Changes == 0 ? "" : p.Changes == 1 ? "1 change" : $"{p.Changes} changes";
                c.Text(right, row.X + row.Width - right.Length * 6.2f * s - 8 * s, row.Y + 6 * s, 11, on ? t.SelectedInk : t.BrassLight);
                c.Text(Cut(p.Doing.Length > 0 ? p.Doing : Names.Of(p.Focus), row.Width - 16 * s, s), row.X + 8 * s, row.Y + 22 * s, 11, on ? t.SelectedInk : t.GreyedBright);
            }
        }
        finally { c.EndScrollWell(); }
        ScrollBar(c, r, content, offset);
    }

    void Detail(IMeitouCanvas c, OutfitView view, PersonView p, UiRect r)
    {
        float s = c.Scale, x = r.X, y = r.Y, w = r.Width;
        var t = c.Tokens;
        c.Text(p.Name, x, y, 16, t.BrassLight);
        if (view.Left == 0 && c.Button("one", new UiRect(x + w - 150 * s, y - 2 * s, 150 * s, 26 * s), "Only this one", disabled: p.Changes == 0, tooltip: $"Get gear for {p.Name} and leave everyone else as they are. If it's somebody else's, that person gets the old piece"))
            Send(new GoCommand(p.Id, true) { Tick = context.Tick });
        y += 30 * s;

        c.Text(p.Picked == Focus.Auto ? $"What matters most (auto picked {Names.Of(p.Focus).ToLowerInvariant()})" : "What matters most", x, y, 11, t.BrassLight, true);
        y += 18 * s;
        float g = 4 * s, bw = (w - 3 * g) / 4, bh = 25 * s;
        for (int i = 0; i < Names.All.Length; i++)
        {
            var (focus, name, tooltip) = Names.All[i];
            if (c.Button("focus" + i, new UiRect(x + i % 4 * (bw + g), y + i / 4 * (bh + g), bw, bh), name, selected: p.Picked == focus, tooltip: tooltip) && p.Picked != focus)
                Send(new FocusCommand(p.Id, focus) { Tick = context.Tick });
        }
        y += 2 * (bh + g) + 8 * s;

        float quarter = w / 4;
        Number(c, x, y, "Armour", p.Now.Protection * 100, p.After.Protection * 100, "%");
        Number(c, x + quarter, y, "Damage", p.Now.Damage, p.After.Damage, "");
        Number(c, x + 2 * quarter, y, "Attack", p.Now.Attack, p.After.Attack, "", "+0;-0;0");
        Number(c, x + 3 * quarter, y, "Speed", p.Now.Run * 100, p.After.Run * 100, "%");
        y += 26 * s;

        var well = new UiRect(x, y, w, r.Y + r.Height - y - (p.Tip.Length > 0 ? 28 * s : 0));
        c.Well(well);
        float row = well.Height / p.Slots.Count, name0 = x + 10 * s, text = x + 82 * s, room = w - 92 * s;
        for (int i = 0; i < p.Slots.Count; i++)
        {
            var slot = p.Slots[i];
            float top = y + i * row + 5 * s;
            c.Text(slot.Slot, name0, top, 12, t.BrassLight);
            c.Text(Cut(slot.Now, room, s), text, top, 12, slot.New is null ? t.Main : t.GreyedBright);
            if (slot.New is not null) c.Text(Cut((slot.New == "nothing" ? "Put away, fists are better" : $"Gets {slot.New}") + (slot.From.Length > 0 ? $" from {slot.From}" : ""), room, s), text, top + 16 * s, 12, t.Good);
            if (slot.Tip.Length > 0) c.Text(Cut($"Look for {slot.Tip}", room, s), text, top + (slot.New is null ? 16 : 32) * s, 11, t.GreyedBright);
        }
        if (p.Tip.Length > 0) c.Text(Cut($"Get this next: {p.Tip}", w, s), x, r.Y + r.Height - 18 * s, 13, t.BrassLight);
    }

    static void Number(IMeitouCanvas c, float x, float y, string name, float now, float after, string unit, string format = "0")
    {
        var t = c.Tokens;
        float s = c.Scale;
        c.Text(name, x, y, 12, t.GreyedBright);
        bool same = MathF.Round(now) == MathF.Round(after);
        c.Text(same ? now.ToString(format) + unit : $"{now.ToString(format)}{unit} > {after.ToString(format)}{unit}", x + (name.Length * 7.2f + 8) * s, y, 12, same ? t.Main : after > now ? t.Good : t.BadBright);
    }

    // The scroll well takes the wheel and a drag on its right edge but draws no bar, so this draws one where the game takes the drag
    static void ScrollBar(IMeitouCanvas c, UiRect well, float content, float offset)
    {
        float most = content - well.Height;
        if (most <= 1) return;
        float s = c.Scale, track = MathF.Max(16, well.Height - 8), thumb = Math.Clamp(track * well.Height / content, MathF.Min(track, 20), track);
        float x = well.X + well.Width - 9 * s;
        c.Well(new UiRect(x, well.Y + 4, 6 * s, track), 3 * s);
        c.PaperCard(new UiRect(x, well.Y + 4 + offset / most * (track - thumb), 6 * s, thumb), 3 * s);
    }

    static string Cut(string text, float width, float scale)
    {
        int most = Math.Max(4, (int)(width / (6.2f * scale)));
        return text.Length <= most ? text : text[..(most - 3)].TrimEnd() + "...";
    }
}
