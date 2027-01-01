using System.Numerics;
using System.Text;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace AutoEquip;

// One simulation side for each clan
sealed class OutfitClans(Func<OutfitSystem> make) : PerClan<OutfitView>(make), IModSaveData, IPausedCommandHandler
{
    protected override object Send(List<(int Clan, OutfitView View)> all) => Coop<OutfitView>.Send(all);
}

// Makes the plan while the window is open, and sees the changes through once you say so. Only what everyone's gear should be best for is saved:
// each swap happens in one go, so when you load a game in the middle of it nothing is missing
sealed class OutfitSystem(PopulationSystem? population, string folder) : IModSaveData, IClanBrain<OutfitView>
{
    const long PlanEveryMs = 2000;      // real time, so game speed doesn't make it work harder
    const int StepTicks = 10;
    const int MostTries = 8;
    const int Patience = 30 * 180;      // give up on someone who's knocked out, fighting or busy with your orders for this long
    const int Longest = 30 * 300;       // and on any one thing after this long, however it goes
    const float TooFar = Planner.Near * 1.5f;       // the one who has it has left, so nobody runs after them
    const float Arm = 45, StoppedArm = 90, Floor = 30;

    internal static volatile bool Wanted;
    internal static volatile OutfitView Published = OutfitView.Empty;

    // Something to fetch and put on. PutAway: something they took off, for the nearest storage with room
    sealed class Errand
    {
        public ulong Who;
        public string Slot = "";
        public ItemInstance? Item;
        public bool PutAway;
        public int Tries, Waited, Spent;
        public Vector3 Sent;
        public bool Walking;
        public bool Emptied;            // they already dropped off the old piece to make room
    }

    readonly Dictionary<ulong, Focus> _picked = [];
    readonly List<Errand> _errands = [];
    readonly List<(ulong Who, ItemInstance Item)> _off = [];
    int _done, _failed;
    readonly HashSet<string> _outOfReach = [];     // storages somebody couldn't get to
    bool _noRoom;
    readonly List<string> _full = [];       // who had no room for something
    string _why = "";       // for the test log
    long _next;
    Scores? _scores;
    Planner? _planner;

    public OutfitView Shown => Published;

    object IClanBrain<OutfitView>.Blank => OutfitView.Empty;

    object IClanBrain<OutfitView>.Screen
    {
        get => Shown;
        set => Put((OutfitView)value);
    }

    // On a player's side of a shared game
    internal static void Receive(WorldSnapshot snapshot) => Coop<OutfitView>.Receive(snapshot, Put);

    static void Put(OutfitView got) => Published = got;

    public void Ready(World world, bool fromSave)
    {
        _errands.Clear();
        _off.Clear();
        (_done, _failed, _next) = (0, 0, 0);
        Published = OutfitView.Empty;
    }

    Planner? Plans()
    {
        if (_planner is null && population?.Data is { } data) _planner = new Planner(data, _scores = new Scores(data));
        return _planner;
    }

    public void SlowWorld(World world)
    {
        Test(world);
        if (_errands.Count > 0 && Alarm)
        {
            Stop(world);
            Clan.Post(world, $"Auto Equip: stopped because the alarm bell rings. {_done} pieces of gear changed so far.");
        }
        if (_errands.Count > 0 && world.Tick % StepTicks == 0) Work(world);
        if (Wanted || Coop.Asked)
        {
            if (Environment.TickCount64 >= _next) Publish(world);
        }
        else if (Coop.Server(world) && Published.People.Count > 0) Published = OutfitView.Empty;     // nobody has the window open
    }

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        bool ours = false;
        foreach (var command in commands)
        {
            switch (command)
            {
                case FocusCommand focus when focus.Focus == Focus.Auto: _picked.Remove(focus.Who); break;
                case FocusCommand focus: _picked[focus.Who] = focus.Focus; break;
                case GoCommand { On: true } go: Start(world, go.Who); break;
                case GoCommand: Stop(world); break;
                case RefreshCommand:
                    Coop.Ask(world);
                    if (!Wanted && Environment.TickCount64 < _next) continue;     // several players can ask at once
                    break;
                default: continue;
            }
            ours = true;
        }
        if (ours && (Wanted || Coop.Asked)) Publish(world);
    }

    // Squads that run themselves, like the townspeople in the Fiefdom mod, get their orders from whoever runs them
    static bool Led(World world, CharacterCold cold) => world.Squads.Find(cold.SquadId) is not { Independent: true };

    List<Person> People(World world)
    {
        var people = new List<Person>();
        var table = world.Characters;
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (Clan.Ours(world, slot) is not { IsPlayer: true, DiedTick: < 0, IsImprisoned: false, Inventory: { } inventory } cold || cold.Faction != Clan.Faction) continue;
            if (SquadRegistry.IsAnimal(cold) || cold.SlaveState != 0 || !Led(world, cold)) continue;
            var id = table.IdOf(slot);
            ulong lasting = world.LastingIds.GetOrGive(id).Value;
            var picked = _picked.GetValueOrDefault(lasting);
            people.Add(new Person(slot, id, cold, inventory, lasting, table.Next[slot].Position, picked, picked == Focus.Auto ? Scores.Auto(cold) : picked, Scores.Level(cold)));
        }
        return people;
    }

    static bool Free(CharacterCold cold) =>
        cold.Medical is not { Incapacitated: true } && cold.InSomething == HeldState.None && cold.Carrying.IsNone && cold.CarriedBy.IsNone && !cold.InCombat;

    static bool Fighting(CharacterCold cold) => cold.InCombat || cold.Medical is { Incapacitated: true };

    // ---- Doing it

    void Start(World world, ulong who)
    {
        if (Plans() is not { } planner) return;
        if (Alarm)
        {
            Clan.Post(world, "Auto Equip: not while the alarm bell rings.");
            return;
        }
        if (_errands.Count > 0) Stop(world);
        (_done, _failed) = (0, 0);
        _full.Clear();
        _off.Clear();
        _outOfReach.Clear();
        var plan = planner.Plan(world, People(world));
        if (who != 0) plan = Needed(planner, plan, who);
        foreach (var change in plan)
            _errands.Add(new Errand { Who = change.Who.Lasting, Slot = change.Slot, Item = change.Item?.Item });
        if (_errands.Count > 0) Work(world);
        else Clan.Post(world, "Auto Equip: everyone already has the best you own.");
    }

    // One person's changes, and those of everyone who gives up something they have on for it, or they'd be left without
    static List<Change> Needed(Planner planner, List<Change> plan, ulong who)
    {
        var needed = plan.Where(c => c.Who.Lasting == who).ToList();
        for (int i = 0; i < needed.Count; i++)
            if (needed[i].Item is { Holder: { } holder } found && planner.Worn(holder.Inventory, needed[i].Slot) == found.Item
                && plan.Find(c => c.Who == holder && c.Slot == needed[i].Slot) is { } theirs && !needed.Contains(theirs)) needed.Add(theirs);
        return needed;
    }

    // Whether my Alarm Bell mod is there and rings: people have a place to be then
    static bool Alarm => AppDomain.CurrentDomain.GetData("sivert.alarmbell.ringing.clan") is Func<int, bool> { } theirs ? theirs(Clan.Faction)
        : AppDomain.CurrentDomain.GetData("sivert.alarmbell.ringing") is Func<bool> { } ringing && ringing();

    void Stop(World world)
    {
        foreach (var p in People(world))
            if (_errands.Find(e => e.Who == p.Lasting && e.Walking) is { } errand) Halt(world, p, errand);
        _errands.Clear();
        _off.Clear();
    }

    // Ends the walk. With more orders behind it they finish it instead, because stopping would take those away too
    static void Halt(World world, Person who, Errand errand)
    {
        if (Ours(who.Cold, errand) && who.Cold.OrderQueue.Count == 1) PlayerOrders.Stop(world, who.Slot, who.Cold);
    }

    static bool Ours(CharacterCold cold, Errand errand) =>
        cold.OrderQueue.Front is { Row: TaskType.MoveCusOrdered } order && Vector3.Distance(order.Point, errand.Sent) < 1;

    // One errand at a time for each person, and nobody sets off while someone is on the way to them. So the first errand can always go on
    void Work(World world)
    {
        if (Plans() is not { } planner) return;
        var people = People(world).ToDictionary(p => p.Lasting);
        var busy = new HashSet<ulong>();
        foreach (var errand in _errands.ToList())
        {
            if (busy.Contains(errand.Who)) continue;
            if (!people.TryGetValue(errand.Who, out var who))
            {
                End(errand, false);
                continue;
            }
            busy.Add(errand.Who);
            if (who.Focus == Focus.Leave)       // picked after the run started
            {
                if (errand.Walking) Halt(world, who, errand);
                _errands.Remove(errand);
                continue;
            }
            if (errand.Item is null)
            {
                if (Fighting(who.Cold))
                {
                    Wait(errand);
                    continue;
                }
                // Until nothing is left, they can have one on the back and one on the hip
                if (TakeOff(planner, who, errand.Slot))
                {
                    if (planner.Worn(who.Inventory, errand.Slot) is null) End(errand, true);
                }
                else if (planner.Worn(who.Inventory, errand.Slot) is { LockedOn: false } worn && errand.Tries++ < 3 && Nearest(world, who.At, worn) is not null)
                    _errands.Insert(_errands.IndexOf(errand), new Errand { Who = who.Lasting, Item = worn, PutAway = true });
                else End(errand, false);
                continue;
            }
            if (errand.PutAway) PutAway(world, planner, errand, who);
            else Fetch(world, planner, people, busy, errand, who);
        }
        if (_errands.Count > 0) return;

        // Everyone is dressed: what they took off and still carry goes in storage
        foreach (var (who, item) in _off.Distinct().ToList())
            if (people.TryGetValue(who, out var p) && Loose(p.Inventory, item) && Nearest(world, p.At, item) is not null)
                _errands.Add(new Errand { Who = who, Item = item, PutAway = true });
        _off.Clear();
        if (_errands.Count == 0) Finished(world);
    }

    void Finished(World world)
    {
        string done = _done == 1 ? "1 piece of gear changed" : $"{_done} pieces of gear changed";
        int missed = _failed - _full.Count;
        string full = _full.Count == 0 ? "" : " No room for: " + string.Join(", ", _full) + ".";
        Clan.Post(world, $"Auto Equip: done, {done}.{full}" + (missed > 0 ? $" {missed} couldn't be reached or didn't fit." : ""));
        _next = 0;
    }

    void End(Errand errand, bool good, string why = "")
    {
        if (TestTick >= 0 && !good) File.AppendAllText(Path.Combine(folder, "failed.txt"), $"{errand.Who} {errand.Slot} {errand.Item?.Name} away {errand.PutAway} tries {errand.Tries} waited {errand.Waited} {why}{_why}\n");
        _why = "";
        _errands.Remove(errand);
        if (errand.PutAway) return;
        if (good) _done++;
        else _failed++;
    }

    // Without room for the old piece they put it in a storage first, and then come back for the new one
    void Swapped(World world, Planner planner, Errand errand, Person who, bool good)
    {
        if (!good && _noRoom && !errand.Emptied && Old(planner, who, errand.Slot, errand.Item!) is { } old && Nearest(world, who.At, old) is not null)
        {
            (errand.Emptied, errand.Tries, errand.Walking) = (true, 0, false);
            _errands.Insert(_errands.IndexOf(errand), new Errand { Who = who.Lasting, Item = old, PutAway = true });
        }
        else End(errand, good);
        _noRoom = false;
    }

    // What has to come off for it: the same kind, or the weapon that's in the way of a crossbow
    static ItemInstance? Old(Planner planner, Person who, string slot, ItemInstance item) => planner.Worn(who.Inventory, slot)
        ?? (slot == Planner.Crossbow && !Planner.Fits(who.Inventory, slot, null, item) ? planner.Worn(who.Inventory, Planner.Weapon) : null);

    static bool Loose(Inventory inventory, ItemInstance item) =>
        inventory.Items.Contains(item) && item.Section == "main" || inventory.Items.Exists(i => i.Contents?.Items.Contains(item) == true);

    void Fetch(World world, Planner planner, Dictionary<ulong, Person> people, HashSet<ulong> busy, Errand errand, Person who)
    {
        var item = errand.Item!;
        if (who.Inventory.Items.Contains(item) && item.Section is not ("main" or "backpack_content"))
        {
            End(errand, true);      // handed to them in a swap
            return;
        }
        if (Loose(who.Inventory, item))
        {
            if (Free(who.Cold)) Swapped(world, planner, errand, who, Swap(world, planner, people, who, item, errand.Slot, who.Inventory, null, null));
            else Wait(errand);
            return;
        }

        var holder = people.Values.FirstOrDefault(p => p.Inventory.All().Contains(item));
        if (holder is not null)
        {
            if (holder.Focus == Focus.Leave)
            {
                End(errand, false);
                return;
            }
            if (Fighting(holder.Cold))
            {
                Wait(errand);
                return;
            }
            if (!busy.Add(holder.Lasting)) return;
            if (Reach(world, errand, who, holder.At)) Swapped(world, planner, errand, who, Swap(world, planner, people, who, item, errand.Slot, holder.Inventory, holder, null));
            return;
        }
        foreach (var (site, machine, storage) in Planner.Storages(world))
        {
            if (!storage.Items.Contains(item)) continue;
            if (Reach(world, errand, who, site.Position, site.Id)) Swapped(world, planner, errand, who, Swap(world, planner, people, who, item, errand.Slot, storage, null, machine));
            return;
        }
        End(errand, false);     // sold, dropped or used
    }

    void PutAway(World world, Planner planner, Errand errand, Person who)
    {
        var item = errand.Item!;
        if (!who.Inventory.All().Contains(item) || Nearest(world, who.At, item) is not var (site, storage))
        {
            End(errand, false);
            return;
        }
        if (!Reach(world, errand, who, site.Position, site.Id)) return;
        if (Out(who.Inventory, item) is { } back)
        {
            item.Rotated = false;
            if (!storage.AddTo("main", item)) back();
            Refresh(who.Cold);
        }
        End(errand, true);
    }

    (BuildSite Site, Inventory Storage)? Nearest(World world, Vector3 from, ItemInstance item) => Planner.Storages(world)
        .Where(s => !_outOfReach.Contains(s.Site.Id) && Planner.Close(s.Site.Position, from) && Stores(s.Machine, item))
        .OrderBy(s => Planner.Flat(s.Site.Position, from)).Select(s => ((BuildSite, Inventory)?)(s.Site, s.Storage)).FirstOrDefault();

    // The game only asks this about loose things, not what someone has on
    static bool Stores(Machine machine, ItemInstance item)
    {
        string section = item.Section;
        item.Section = "main";
        bool stores = ProductionSystem.Stores(machine, item);
        item.Section = section;
        return stores;
    }

    void Wait(Errand errand)
    {
        errand.Waited += StepTicks;
        if (errand.Waited > Patience) End(errand, false);
    }

    // True when they're there. Otherwise they walk, unless they're knocked out, fighting or doing something you asked for
    bool Reach(World world, Errand errand, Person who, Vector3 to, string? storage = null)
    {
        if ((errand.Spent += StepTicks) > Longest || Planner.Flat(who.At, to) > TooFar)
        {
            Halt(world, who, errand);
            End(errand, false, "too far or too long");
            return false;
        }
        if (!Free(who.Cold))
        {
            Wait(errand);
            return false;
        }
        bool walking = Ours(who.Cold, errand) && errand.Walking, idle = who.Cold.OrderQueue.Front is null;
        if (!walking && !idle)
        {
            Wait(errand);
            return false;
        }
        // A storage can stand on a floor the walking map doesn't have. The game knows where to stand for it, and when that's close enough
        var production = storage is null ? null : world.SystemOf<ProductionSystem>();
        if (production is not null) to = production.MachineGoal(world, storage!, who.At) ?? to;
        float away = Planner.Flat(who.At, to);
        if (production?.AtInventory(world, world.Characters.Next[who.Slot], storage!) == true || (production is null || !walking && errand.Tries > 2) && MathF.Abs(who.At.Y - to.Y) < Floor && away < (walking || errand.Tries == 0 ? Arm : StoppedArm))
        {
            if (walking) Halt(world, who, errand);
            return true;
        }
        if (walking)
        {
            if (Planner.Flat(errand.Sent, to) > 150 && who.Cold.OrderQueue.Count == 1) Send(world, errand, who, to);      // the one they're walking to has moved on
            return false;
        }
        if (errand.Tries++ < (errand.PutAway ? 3 : MostTries)) Send(world, errand, who, to);
        else if (errand.PutAway && _outOfReach.Add(storage!)) errand.Tries = 0;      // on to the next nearest
        else End(errand, false, $"away {away:0} up {who.At.Y - to.Y:0}");
        return false;
    }

    static void Send(World world, Errand errand, Person who, Vector3 to)
    {
        (errand.Sent, errand.Walking) = (to, true);
        world.GiveOrder(who.Id, TaskType.MoveCusOrdered, point: to);
    }

    // Takes an item out of an inventory or the bag in it. Gives back how to undo it, null when it isn't there
    static Action? Out(Inventory from, ItemInstance item)
    {
        var grid = from.Items.Contains(item) ? from : from.Items.Find(i => i.Contents?.Items.Contains(item) == true)?.Contents;
        if (grid is null) return null;
        int at = grid.Items.IndexOf(item);
        var (section, x, y, turned) = (item.Section, item.X, item.Y, item.Rotated);
        grid.Items.RemoveAt(at);
        return () =>
        {
            (item.Rotated, item.Section, item.X, item.Y) = (turned, section, x, y);
            grid.Items.Insert(Math.Min(at, grid.Items.Count), item);
        };
    }

    // The new piece on and the old one somewhere, or nothing at all
    bool Swap(World world, Planner planner, Dictionary<ulong, Person> people, Person who, ItemInstance item, string slot, Inventory from, Person? holder, Machine? store)
    {
        if (slot == Planner.Bolts) return Take(who, item, from, holder);
        if (!planner.CanWear(who.Cold, slot, item)) { _why = "can't wear"; return false; }
        var old = Old(planner, who, slot, item);
        if (old is { LockedOn: true } || Out(from, item) is not { } undoItem) return false;
        var undoOld = old is null ? null : Out(who.Inventory, old);
        item.Rotated = false;
        if (!InventoryCommands.TryEquip(who.Inventory, item, who.Cold))
        {
            undoOld?.Invoke();
            undoItem();
            _why = "doesn't fit, has " + string.Join(", ", who.Inventory.Items.Where(i => i.Section is "back" or "hip").Select(i => $"{i.Name} {i.Section} {i.Width}x{i.Height}")) + $", new {item.Width}x{item.Height}";
            return false;
        }
        if (old is not null && !Place(planner, who, old, planner.SlotOf(old) ?? slot, holder, store))
        {
            who.Inventory.Items.Remove(item);
            undoOld!();
            undoItem();
            (_noRoom, _why) = (true, "no room for the old one");
            return false;
        }
        Refresh(who.Cold);
        if (holder is not null) Refresh(holder.Cold);
        return true;
    }

    // Bolts. When more people are coming for the same stack, each takes an equal part
    bool Take(Person who, ItemInstance item, Inventory from, Person? holder)
    {
        int had = item.Quantity, sharing = Math.Max(1, _errands.Count(e => e.Item == item && e.Slot == Planner.Bolts)), part = (had + sharing - 1) / sharing;
        if (part < had)
        {
            if (!from.All().Contains(item)) return false;
            var mine = item.WithQuantity(part);
            mine.Rotated = false;
            int got = who.Inventory.Add(mine) ? part : part - mine.Quantity;
            item.Quantity -= got;
            if (got > 0)
            {
                Refresh(who.Cold);
                if (holder is not null) Refresh(holder.Cold);
                return true;
            }
            _full.Add($"{item.Name.Trim()} ({who.Cold.Name})");
            return false;
        }
        if (Out(from, item) is not { } undo) return false;
        item.Rotated = false;
        if (!who.Inventory.Add(item))
        {
            undo();
            if (item.Quantity < had)        // not all of them, but they have bolts
            {
                Refresh(who.Cold);
                if (holder is not null) Refresh(holder.Cold);
                return true;
            }
            _full.Add($"{item.Name.Trim()} ({who.Cold.Name})");
            return false;
        }
        Refresh(who.Cold);
        if (holder is not null) Refresh(holder.Cold);
        return true;
    }

    // Where the old piece goes: to the one who's waiting for it, on whoever just gave theirs away, in the storage they stand at, or in their own bag
    bool Place(Planner planner, Person who, ItemInstance old, string slot, Person? holder, Machine? store)
    {
        var waiting = _errands.Find(e => e.Item == old && !e.PutAway);
        if (holder is not null && (waiting is null || waiting.Who == holder.Lasting) && planner.Worn(holder.Inventory, slot) is null && planner.CanWear(holder.Cold, slot, old)
            && InventoryCommands.TryEquip(holder.Inventory, old, holder.Cold)) return true;
        if (waiting is null && store is not null)
        {
            old.Section = "main";
            if (ProductionSystem.Stores(store, old) && store.Storage!.AddTo("main", old)) return true;
        }
        if (who.Inventory.Add(old))
        {
            if (waiting is null) _off.Add((who.Lasting, old));
            return true;
        }
        if (holder is not null && holder.Inventory.Add(old))
        {
            if (waiting is null) _off.Add((holder.Lasting, old));
            return true;
        }
        // Full pockets: the other one wears it until it's fetched, or it can wait in the storage for whoever wants it
        if (holder is not null && planner.Worn(holder.Inventory, slot) is null && planner.CanWear(holder.Cold, slot, old) && InventoryCommands.TryEquip(holder.Inventory, old, holder.Cold)) return true;
        old.Section = "main";
        return store is not null && ProductionSystem.Stores(store, old) && store.Storage!.AddTo("main", old);
    }

    bool TakeOff(Planner planner, Person who, string slot)
    {
        if (planner.Worn(who.Inventory, slot) is not { } worn) return true;
        if (Out(who.Inventory, worn) is not { } undo) return false;
        if (who.Inventory.Add(worn))
        {
            Refresh(who.Cold);
            return true;
        }
        undo();
        return false;
    }

    void Refresh(CharacterCold cold)
    {
        if (population?.Data is { } data) CharacterRefresh.Refresh(data, cold, CharacterRefreshKind.Equipment);
    }

    // ---- Showing it

    void Publish(World world)
    {
        _next = Environment.TickCount64 + PlanEveryMs;
        if (Plans() is not { } planner || _scores is not { } scores) return;
        var people = People(world);
        var changes = planner.Plan(world, people).ToLookup(c => c.Who.Lasting);
        var views = new List<PersonView>(people.Count);
        foreach (var p in people)
        {
            var slots = new List<SlotView>();
            var now = new List<ItemInstance>();
            var after = new List<ItemInstance>();
            (string Tip, float Gain) top = ("", 0);
            string[] kinds = [p.Focus == Focus.Crossbow ? Planner.Crossbow : Planner.Weapon, .. Planner.Armour.Select(a => a.Slot)];
            foreach (string slot in kinds)
            {
                var worn = planner.Worn(p.Inventory, slot);
                var change = changes[p.Lasting].FirstOrDefault(c => c.Slot == slot);
                var next = change is null ? worn : change.Item?.Item;
                if (worn is not null) now.Add(worn);
                if (next is not null) after.Add(next);
                bool closed = slot is not (Planner.Weapon or Planner.Crossbow) && InventoryCommands.SectionClosed(p.Cold, slot);
                var tip = closed ? ("", 0) : planner.Tip(p, slot, next);
                if (tip.Item2 > top.Gain) top = (tip.Item1, tip.Item2);
                slots.Add(new SlotView(Planner.NameOf(slot), worn is null ? closed ? "can't wear any" : "nothing" : planner.Shown(worn),
                    change is null ? null : change.Item is { } found ? planner.Shown(found.Item) : "nothing",
                    change?.Item is not { } from ? "" : from.Holder is null ? from.Place : from.Holder == p ? "their own bag" : from.Holder.Cold.Name, tip.Item1));
            }
            if (p.Focus == Focus.Crossbow && planner.Worn(p.Inventory, Planner.Crossbow) is var held && (changes[p.Lasting].FirstOrDefault(c => c.Slot == Planner.Crossbow)?.Item?.Item ?? held) is { } bow && planner.NeedsBolts(bow))
            {
                var bolts = p.Inventory.All().Where(i => planner.Loads(bow, i)).ToList();
                var found = changes[p.Lasting].FirstOrDefault(c => c.Slot == Planner.Bolts)?.Item;
                slots.Insert(1, new SlotView("Bolts", bolts.Count == 0 ? "nothing" : bolts[0].Name.Trim(), found?.Item.Name.Trim(), found is null ? "" : found.Holder?.Cold.Name ?? found.Place,
                    bolts.Count == 0 && found is null ? "bolts, there are none in your storage" : ""));
                if (bolts.Count == 0 && found is null) top = ("bolts for the crossbow", 9);
            }
            string doing = _errands.Find(e => e.Who == p.Lasting) is not { } errand ? "" : errand.PutAway ? "Putting old gear away"
                : errand.Item is null ? "Changing" : $"Getting {errand.Item.Name.Trim()}";
            views.Add(new PersonView(p.Lasting, p.Cold.Name, p.Picked, p.Focus, slots, scores.Sum(p.Cold, now), scores.Sum(p.Cold, after), top.Tip, doing));
        }
        Published = new OutfitView(views, _errands.Count);
    }

    // ---- Saving

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        w.Write(1);
        w.Write(_picked.Count);
        foreach (var (id, focus) in _picked.OrderBy(p => p.Key))
        {
            w.Write(id);
            w.Write((byte)focus);
        }
    }

    public void Read(Stream stream)
    {
        using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        _picked.Clear();
        if (r.ReadInt32() != 1) return;
        for (int i = r.ReadInt32(); i > 0; i--) _picked[r.ReadUInt64()] = (Focus)Math.Min(r.ReadByte(), (byte)Focus.Leave);
    }

    // For testing without the game's window: MEITOU_OUTFIT_TEST=<tick> writes everyone's gear and the plan to test.txt, and again until it's done
    static readonly long TestTick = long.TryParse(Environment.GetEnvironmentVariable("MEITOU_OUTFIT_TEST"), out long at) ? at : -1;
    long _testStart = -1;

    void Test(World world)
    {
        if (TestTick < 0) return;
        if (_testStart < 0) _testStart = world.Tick;
        long at = world.Tick - _testStart;
        if (at == TestTick - 1) Dump(world, "before");
        if (at == TestTick) Start(world, 0);
        if (at > TestTick && (at - TestTick) % 300 == 0) Dump(world, $"{(at - TestTick) / 30} s in");
    }

    void Dump(World world, string when)
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        Publish(world);
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        using var log = new StreamWriter(Path.Combine(folder, "test.txt"), append: true);
        var gear = People(world).SelectMany(p => p.Inventory.All()).Concat(Planner.Storages(world).SelectMany(s => s.Storage.All())).Where(i => _planner!.SlotOf(i) is not null).ToList();
        log.WriteLine($"== {when}, tick {world.Tick}, {_errands.Count} left, {_done} done, {_failed} failed, {gear.Count} pieces of gear ({gear.Distinct().Count()} different), {ms:0.0} ms");
        foreach (var p in Published.People)
        {
            log.WriteLine($"{p.Name} [{p.Picked}/{p.Focus}] armour {p.Now.Protection:0.00}>{p.After.Protection:0.00} damage {p.Now.Damage:0}>{p.After.Damage:0} run {p.Now.Run:0.00}>{p.After.Run:0.00} | {p.Doing} | next: {p.Tip}");
            foreach (var s in p.Slots) log.WriteLine($"    {s.Slot,-8} {s.Now} {(s.New is null ? "" : $"-> {s.New} from {s.From}")}  tip: {s.Tip}");
        }
    }
}
