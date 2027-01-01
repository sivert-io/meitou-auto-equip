using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace AutoEquip;

sealed record Person(int Slot, CharacterId Id, CharacterCold Cold, Inventory Inventory, ulong Lasting, Vector3 At, Focus Picked, Focus Focus, float Level);

// Something in one of your storages. A person's things have Holder set instead
sealed record Found(ItemInstance Item, Person? Holder, string Site, string Place, Vector3 At);

// Item null: take off what they have there (a martial artist's weapon)
sealed record Change(Person Who, string Slot, Found? Item);

// Shares out the gear, slot by slot
sealed class Planner(PopulationData data, Scores scores)
{
    public const float Near = 2500;             // nobody walks further than this for a helmet
    const float Worth = 0.06f, TradeWorth = 0.12f;

    public static readonly (string Slot, string Name)[] Armour = [("head", "Head"), ("armour", "Body"), ("shirt", "Shirt"), ("legs", "Legs"), ("boots", "Boots")];
    public const string Weapon = "weapon", Crossbow = "crossbow", Bolts = "bolts";

    public static string NameOf(string slot) => slot switch { Weapon => "Weapon", Crossbow => "Crossbow", Bolts => "Bolts", _ => Armour.First(a => a.Slot == slot).Name };

    // The slot an item goes in, null for anything this mod leaves alone
    public string? SlotOf(ItemInstance item) => item.Quantity != 1 || item.IsLocked || item.LockedOn ? null
        : item.Type == FcsRecordType.Crossbow ? Crossbow
        : item.Type == FcsRecordType.Weapon ? scores.Combat.Weapon(item.Record) is { IsUnarmed: false } ? Weapon : null
        : item.Type == FcsRecordType.Armour && Armour.Any(a => InventoryCommands.SectionSlot(a.Slot) == item.AttachSlot)
            ? Armour.First(a => InventoryCommands.SectionSlot(a.Slot) == item.AttachSlot).Slot : null;

    public ItemInstance? Worn(Inventory inventory, string slot) => slot switch
    {
        // The one in hand: the back comes before the hip. A second weapon is a spare and stays where it is
        Weapon => inventory.Items.Find(i => i.Section == "back" && SlotOf(i) == Weapon) ?? inventory.Items.Find(i => i.Section == "hip" && SlotOf(i) == Weapon),
        Crossbow => inventory.Items.Find(i => i.Section is "back" or "hip" && i.Type == FcsRecordType.Crossbow),
        _ => inventory.Items.Find(i => i.Section == slot),
    };

    public static IEnumerable<(BuildSite Site, Machine Machine, Inventory Storage)> Storages(World world)
    {
        foreach (var machine in world.Machines.All)
            if (machine.Storage is { } storage && world.Buildings.Find(machine.Site) is { Complete: true } site && site.Owner == Clan.Faction)
                yield return (site, machine, storage);
    }

    public bool CanWear(CharacterCold cold, string slot, ItemInstance item)
    {
        string section = slot is Weapon or Crossbow ? "back" : slot;
        return !InventoryCommands.SectionClosedFor(cold, section, item) && item.WearableBy(WearAsks.Of(cold, item.Record, section));
    }

    // Whether a weapon has room on their back or hip beside the spares they keep there
    public static bool Fits(Inventory inventory, string slot, ItemInstance? worn, ItemInstance item)
    {
        if (slot is not (Weapon or Crossbow)) return true;
        bool Room(string section, int width, int height)
        {
            int used = inventory.Items.Where(i => i.Section == section && i != worn).Sum(i => i.Rotated ? i.Width : i.Height);
            return item.Width <= width && item.Height <= height - used;
        }
        return Room("back", 10, 2) || Room("hip", 7, 1);
    }

    float Score(Person p, string slot, ItemInstance item) => slot switch
    {
        Weapon => scores.Weapon(item.Record, item.CompanyId, item.MaterialId, Graded(item.Level) * 0.01f) is { } w ? scores.Weapon(p.Focus, p.Cold, w) : float.MinValue,
        Crossbow => scores.Crossbow(p.Cold, item.Record, Graded(item.Level)),
        _ => scores.Armour(p.Focus, item.Record, Graded(item.Level)),
    };

    // Things are compared by the grade the game shows, or two people would trade axes that look exactly the same
    static int Graded(int level) => level < 18 ? 5 : level < 38 ? 20 : level < 58 ? 40 : level < 78 ? 60 : level < 93 ? 80 : 95;

    IEnumerable<string> SlotsFor(Person p) => p.Focus switch
    {
        Focus.Crossbow => [Crossbow, .. Armour.Select(a => a.Slot)],
        Focus.Fists => Armour.Select(a => a.Slot),
        _ => [Weapon, .. Armour.Select(a => a.Slot)],
    };

    public List<Change> Plan(World world, IReadOnlyList<Person> people)
    {
        var pool = new Dictionary<string, List<Found>>();
        void Add(string slot, Found found) => (pool.TryGetValue(slot, out var list) ? list : pool[slot] = []).Add(found);
        foreach (var p in people)
        {
            if (p.Focus == Focus.Leave) continue;
            foreach (var item in p.Inventory.Items)
            {
                if (item.Contents is { } bag)
                {
                    foreach (var inside in bag.Items)
                        if (SlotOf(inside) is { } s) Add(s, new Found(inside, p, "", p.Cold.Name, p.At));
                    continue;
                }
                if (SlotOf(item) is not { } slot) continue;
                // A spare on the hip, or the melee weapon of someone who shoots, isn't up for grabs
                if (item.Section is "back" or "hip" && (Worn(p.Inventory, slot) != item || slot == Weapon && p.Focus == Focus.Crossbow)) continue;
                Add(slot, new Found(item, p, "", p.Cold.Name, p.At));
            }
        }
        foreach (var (site, _, storage) in Storages(world))
            foreach (var item in storage.Items)
                if (SlotOf(item) is { } slot) Add(slot, new Found(item, null, site.Id, site.CustomName is { Length: > 0 } name ? name : site.Name, site.Position));

        var changes = new List<Change>();
        foreach (var p in people)
            if (p.Focus == Focus.Fists && Worn(p.Inventory, Weapon) is { LockedOn: false }) changes.Add(new Change(p, Weapon, null));
        foreach (var (slot, items) in pool) Share(slot, items, [.. people.Where(p => p.Focus != Focus.Leave && SlotsFor(p).Contains(slot) && Worn(p.Inventory, slot) is not { IsLocked: true })], changes);
        var taken = new Dictionary<ItemInstance, int>();        // how many people get a part of each stack
        foreach (var p in people)
            if (p.Focus == Focus.Crossbow && (changes.Find(c => c.Who == p && c.Slot == Crossbow)?.Item?.Item ?? Worn(p.Inventory, Crossbow)) is { } bow
                && !p.Inventory.All().Any(i => Loads(bow, i)) && Spare(world, people, p, bow, taken) is { } bolts)
            {
                taken[bolts.Item] = taken.GetValueOrDefault(bolts.Item) + 1;
                changes.Add(new Change(p, Bolts, bolts));
            }
        return changes;
    }

    public bool NeedsBolts(ItemInstance bow) => scores.Combat.Crossbow(bow.Record) is { InfiniteAmmo: false };

    // Whether these are bolts for that crossbow
    public bool Loads(ItemInstance bow, ItemInstance item)
    {
        if (scores.Combat.Crossbow(bow.Record) is not { } x) return false;
        for (int k = 0; k < x.AmmoCount; k++)
            if (x.AmmoAt(k) == item.Record) return true;
        return false;
    }

    // Bolts from storage first, then from someone who isn't set to use a crossbow
    // A stack nobody gets yet, or else a part of one
    Found? Spare(World world, IReadOnlyList<Person> people, Person p, ItemInstance bow, Dictionary<ItemInstance, int> taken)
    {
        var all = Storages(world).Where(s => Close(s.Site.Position, p.At)).OrderBy(s => Flat(s.Site.Position, p.At))
            .SelectMany(s => s.Storage.Items.Select(i => new Found(i, null, s.Site.Id, s.Site.CustomName is { Length: > 0 } name ? name : s.Site.Name, s.Site.Position)))
            .Concat(people.Where(o => o != p && o.Focus is not (Focus.Crossbow or Focus.Leave) && Worn(o.Inventory, Crossbow) is null && Close(o.At, p.At))
                .SelectMany(o => o.Inventory.Items.Select(i => new Found(i, o, "", o.Cold.Name, o.At))))
            .Where(f => !f.Item.IsLocked && Loads(bow, f.Item)).ToList();
        return all.Find(f => !taken.ContainsKey(f.Item)) ?? all.Find(f => f.Item.Quantity > taken[f.Item]);
    }

    // One step at a time: the free piece or the trade that helps the most, until nothing helps enough. A trade counts what both of them get out of
    // it, and good fighters count more, so nobody gives up their armour for next to nothing
    void Share(string slot, List<Found> items, List<Person> people, List<Change> changes)
    {
        int n = people.Count, m = items.Count;
        if (n == 0 || m == 0) return;
        var value = new float[n, m];
        var has = new int[n];
        var owner = new int[m];
        Array.Fill(owner, -1);
        for (int i = 0; i < n; i++)
        {
            var p = people[i];
            var worn = Worn(p.Inventory, slot);
            has[i] = items.FindIndex(f => f.Item == worn);
            if (has[i] >= 0) owner[has[i]] = i;
            for (int j = 0; j < m; j++)
                value[i, j] = j == has[i] || (items[j].Holder == p || Close(items[j].At, p.At)) && CanWear(p.Cold, slot, items[j].Item) && Fits(p.Inventory, slot, worn ?? (slot == Crossbow ? Worn(p.Inventory, Weapon) : null), items[j].Item) ? Score(p, slot, items[j].Item) : float.NaN;
        }
        var first = (int[])has.Clone();
        float nothing = slot is Weapon or Crossbow ? -2 : 0;
        float Has(int i) => has[i] < 0 ? nothing : value[i, has[i]];
        float Counts(int i) => people[i].Focus == Focus.Speed ? 0.7f : 1 + people[i].Level / 50;

        for (int round = 0; round < 4 * n; round++)
        {
            (float Gain, int Who, int What) best = (0, -1, -1);
            for (int i = 0; i < n; i++)
                for (int j = 0; j < m; j++)
                {
                    if (j == has[i] || float.IsNaN(value[i, j])) continue;
                    float mine = value[i, j] - Has(i);
                    if (mine < Worth) continue;
                    float gain = mine * Counts(i);
                    if (owner[j] is >= 0 and var other)
                    {
                        float left = has[i] < 0 ? nothing : value[other, has[i]];
                        if (float.IsNaN(left)) left = nothing;
                        gain += (left - value[other, j]) * Counts(other);
                        if (gain < TradeWorth) continue;
                    }
                    if (gain > best.Gain) best = (gain, i, j);
                }
            if (best.Who < 0) break;
            var (who, what) = (best.Who, best.What);
            int old = has[who], from = owner[what];
            (has[who], owner[what]) = (what, who);
            if (from >= 0) has[from] = old >= 0 && !float.IsNaN(value[from, old]) && value[from, old] > nothing ? old : -1;
            if (old >= 0) owner[old] = from >= 0 && has[from] == old ? from : -1;
        }
        for (int i = 0; i < n; i++)
            if (has[i] != first[i] && has[i] >= 0) changes.Add(new Change(people[i], slot, items[has[i]]));
    }

    public static bool Close(Vector3 a, Vector3 b) => Flat(a, b) < Near;
    public static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z));

    // ---- What to get next

    List<(string Record, string Name, string Slot)>? _sold;

    const int Common = 3;       // in this many shop lists, so it isn't one town's own thing

    // What shops sell or you can learn to make. Uniques and the odd things only some characters wear are left out
    List<(string Record, string Name, string Slot)> Sold
    {
        get
        {
            if (_sold is not null) return _sold;
            _sold = [];
            var shops = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var list in data.Db.OfType(FcsRecordType.VendorList).Concat(data.Db.OfType(FcsRecordType.Research)))
                foreach (string name in list.ReferenceLists)
                    foreach (var r in list.GetReferences(name))
                    {
                        if (r.TargetStringId.Length > 0) shops[r.TargetStringId] = shops.GetValueOrDefault(r.TargetStringId) + (list.Type == FcsRecordType.Research ? Common : 1);
                    }
            foreach (var (id, count) in shops)
            {
                if (count < Common || data.Db.Find(id) is not { Type: FcsRecordType.Armour or FcsRecordType.Crossbow or FcsRecordType.Weapon } record) continue;
                if (data.Items.Create(id, 1) is { } item && SlotOf(item) is { } slot) _sold.Add((id, record.Name.Trim(), slot));
            }
            return _sold;
        }
    }

    readonly Dictionary<string, ItemInstance?> _samples = [];
    ItemInstance? Sample(string record) => _samples.TryGetValue(record, out var item) ? item : _samples[record] = data.Items.Create(record, 1);

    // The best thing of a grade up that they could wear, and how much better it is. Nothing when what they have is as good
    public (string Tip, float Gain) Tip(Person p, string slot, ItemInstance? has)
    {
        if (p.Focus == Focus.Leave || slot == Weapon && p.Focus == Focus.Fists) return ("", 0);
        int grade = has is null ? 60 : Next(slot is Weapon ? has.Level : has.GearLevel);
        if (grade == 0) return ("", 0);
        float now = has is null ? 0 : Score(p, slot, has), most = float.MinValue;
        string name = "";
        foreach (var (record, shown, kind) in Sold)
        {
            if (kind != slot || Sample(record) is not { } sample || !CanWear(p.Cold, slot, sample)) continue;
            float score = slot switch
            {
                Weapon => scores.Weapon(record, "", "", grade * 0.01f) is { } w ? scores.Weapon(p.Focus, p.Cold, w) : float.MinValue,
                Crossbow => scores.Crossbow(p.Cold, record, grade),
                _ => scores.Armour(p.Focus, record, grade),
            };
            if (score > most) (name, most) = (shown, score);
        }
        if (name.Length == 0) return ("", 0);
        float gain = has is null ? slot is Weapon or Crossbow ? 2 : most : most - now;
        return gain < 0.08f ? ("", 0) : ($"{name} [{GradeName(grade)}]", gain);
    }

    static int Next(int level) => level < 55 ? 60 : level < 75 ? 80 : level < 93 ? 95 : 0;

    public static string GradeName(int level) => ArmourTooltip.GradeNames[level < 18 ? 0 : level < 38 ? 1 : level < 58 ? 2 : level < 78 ? 3 : level < 93 ? 4 : 5];

    public string Shown(ItemInstance item) => item.Name.Trim() + (item.Type == FcsRecordType.Armour && item.Level > 0 || item.Type is FcsRecordType.Weapon or FcsRecordType.Crossbow
        ? $" [{GradeName(item.Level)}]" : "");
}
