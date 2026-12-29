using Meitou.Data.Ui;
using Meitou.Modding;
using Meitou.Simulation;

namespace AutoEquip;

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

    int _most;      // how much there was to do when it started, for the progress bar

    void Draw(IMeitouCanvas c, UiRect r)
    {
        var view = OutfitSystem.Published;
        float s = c.Scale, pad = 12 * s, x = r.X + pad, y = r.Y + pad * 0.7f, w = r.Width - 2 * pad, foot = r.Y + r.Height - 44 * s, bottom = foot - 10 * s;
        var t = c.Tokens;
        if (view.People.Count == 0)
        {
            c.Text("Looking through your gear...", x, y, 12, t.GreyedBright);
            return;
        }

        int changes = view.People.Sum(p => p.Changes);
        _most = view.Left > 0 ? Math.Max(_most, view.Left) : 0;
        c.Rule(x, foot, w, soft: true);
        float ty = foot + 18 * s;
        if (view.Left > 0)
        {
            float wide = c.Text($"{view.Left} of {_most} left to do", x, ty, 13, t.Main);
            c.ProgressBar("progress", new UiRect(x + wide + 16 * s, ty + 3 * s, w - wide - 142 * s, 9 * s), 1 - (float)view.Left / _most);
            if (c.Button("stop", new UiRect(x + w - 110 * s, foot + 9 * s, 110 * s, 32 * s), "Stop", danger: true, tooltip: "Everyone keeps what they have on now")) Send(new GoCommand(0, false) { Tick = context.Tick });
        }
        else
        {
            c.Text(changes == 0 ? "Everyone already has the best you own." : changes == 1 ? "1 piece of gear to change." : $"{changes} pieces of gear to change.", x, ty, 13, changes == 0 ? t.GreyedBright : t.Main);
            if (c.PaperButton("all", new UiRect(x + w - 160 * s, foot + 9 * s, 160 * s, 32 * s), "Equip everyone", disabled: changes == 0, tooltip: "They swap with each other and fetch the rest from your storage")) Send(new GoCommand(0, true) { Tick = context.Tick });
        }

        float leftW = w * 0.34f, gap = 16 * s;
        People(c, view, new UiRect(x, y, leftW, bottom - y));
        var person = view.People.FirstOrDefault(p => p.Id == _chosen) ?? view.People[0];
        _chosen = person.Id;
        Detail(c, view, person, new UiRect(x + leftW + gap, y, w - leftW - gap, bottom - y));
    }

    void People(IMeitouCanvas c, OutfitView view, UiRect r)
    {
        float s = c.Scale;
        var t = c.Tokens;
        Look.List(c, "people", r, view.People.Count, 40 * s, (i, row) =>
        {
            var p = view.People[i];
            bool on = p.Id == _chosen;
            if (Look.Row(c, "person" + i, row, on)) _chosen = p.Id;
            float top = row.Y + (row.Height - 32 * s) / 2, wide = 0;
            if (p.Changes > 0) wide = Look.Right(c, p.Changes == 1 ? "1 change" : $"{p.Changes} changes", row.X + row.Width - 10 * s, top + 2 * s, 11, t.BrassLight);
            c.Text(Look.Fit(c, p.Name, row.Width - wide - 30 * s, 13), row.X + 10 * s, top, 13, on ? t.PaperLight : t.Main);
            c.Text(Look.Fit(c, p.Doing.Length > 0 ? p.Doing : Names.Of(p.Focus), row.Width - 20 * s, 11), row.X + 10 * s, top + 18 * s, 11, t.GreyedBright);
        });
    }

    void Detail(IMeitouCanvas c, OutfitView view, PersonView p, UiRect r)
    {
        float s = c.Scale, x = r.X, y = r.Y, w = r.Width;
        var t = c.Tokens;
        c.Text(p.Name, x, y, 16, t.BrassLight);
        if (view.Left == 0 && c.Button("one", new UiRect(x + w - 150 * s, y - 2 * s, 150 * s, 26 * s), "Equip this one", disabled: p.Changes == 0, tooltip: $"Get gear for {p.Name} and leave everyone else as they are. If it's somebody else's, that person gets the old piece"))
            Send(new GoCommand(p.Id, true) { Tick = context.Tick });
        y += 34 * s;

        c.Text(p.Picked == Focus.Auto ? $"What matters most (auto picked {Names.Of(p.Focus).ToLowerInvariant()})" : "What matters most", x, y, 11, t.BrassLight, true);
        y += 18 * s;
        float g = 5 * s, bw = (w - 3 * g) / 4, bh = 25 * s;
        for (int i = 0; i < Names.All.Length; i++)
        {
            var (focus, name, tooltip) = Names.All[i];
            if (Look.Option(c, "focus" + i, new UiRect(x + i % 4 * (bw + g), y + i / 4 * (bh + g), bw, bh), name, p.Picked == focus, tooltip) && p.Picked != focus)
                Send(new FocusCommand(p.Id, focus) { Tick = context.Tick });
        }
        y += 2 * (bh + g) + 12 * s;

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
            float top = y + i * row + 7 * s;
            if (i > 0) c.Rule(name0, y + i * row, w - 20 * s, soft: true);
            c.Text(slot.Slot, name0, top, 12, t.BrassLight);
            c.Text(Look.Fit(c, slot.Now, room, 12), text, top, 12, slot.New is null ? t.Main : t.GreyedBright);
            if (slot.New is not null) c.Text(Look.Fit(c, (slot.New == "nothing" ? "Put away, fists are better" : $"Gets {slot.New}") + (slot.From.Length > 0 ? $" from {slot.From}" : ""), room, 12), text, top + 16 * s, 12, t.Good);
            if (slot.Tip.Length > 0) c.Text(Look.Fit(c, $"Look for {slot.Tip}", room, 12), text, top + (slot.New is null ? 16 : 32) * s, 11, t.GreyedBright);
        }
        if (p.Tip.Length > 0) c.Text(Look.Fit(c, $"Get this next: {p.Tip}", w, 13), x, r.Y + r.Height - 18 * s, 13, t.BrassLight);
    }

    static void Number(IMeitouCanvas c, float x, float y, string name, float now, float after, string unit, string format = "0")
    {
        var t = c.Tokens;
        float s = c.Scale;
        c.Text(name, x, y, 12, t.GreyedBright);
        bool same = MathF.Round(now) == MathF.Round(after);
        c.Text(same ? now.ToString(format) + unit : $"{now.ToString(format)}{unit} > {after.ToString(format)}{unit}", x + Look.Measure(c, name, 12) + 7 * s, y, 12, same ? t.Main : after > now ? t.Good : t.BadBright);
    }

}
