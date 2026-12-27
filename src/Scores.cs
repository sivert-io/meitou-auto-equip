using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace AutoEquip;

// How good a piece of gear is for someone, from the game's own armour and damage formulas
sealed class Scores(PopulationData data)
{
    // How much each thing counts. The factors (dodge, speed...) multiply across the pieces someone wears, so their logarithms add up
    readonly record struct Weights(float Protect, float Damage, float Swing, float Attack, float Defence, float Dodge, float Dexterity, float Run,
        float Unarmed = 0, float Aim = 0, float Stealth = 0);

    static Weights Of(Focus focus) => focus switch
    {
        Focus.Protection => new(3f, 0.4f, 0.4f, 0.5f, 1f, 0.1f, 0.2f, 0.2f),
        Focus.Damage => new(1.1f, 1.5f, 1.3f, 1.5f, 0.8f, 0.1f, 1f, 0.4f),
        Focus.Fists => new(0.7f, 1.2f, 1.2f, 1.5f, 0.5f, 1.5f, 1f, 0.5f, Unarmed: 1.5f),
        Focus.Crossbow => new(0.9f, 0, 0, 0, 0.3f, 0.2f, 0.8f, 0.5f, Aim: 2f),
        Focus.Stealth => new(0.3f, 0.3f, 0.3f, 0.3f, 0.3f, 0.6f, 0.5f, 0.8f, Stealth: 2f),
        _ => new(0.4f, 0.1f, 0.1f, 0.1f, 0.1f, 0.2f, 0.8f, 3f),
    };

    public CombatDatabase Combat => data.Combat;

    readonly Dictionary<(string, int), ArmourPiece?> _pieces = [];
    string[]? _parts;

    // The body parts armour is made for. The rare ones belong to animals and other odd bodies
    string[] Parts => _parts ??= [.. Combat.Armours.SelectMany(a => a.Coverage).GroupBy(c => c.PartStringId).OrderByDescending(g => g.Count()).Take(7).Select(g => g.Key)];

    public ArmourPiece? Piece(string record, int level)
    {
        if (_pieces.TryGetValue((record, level), out var piece)) return piece;
        piece = Combat.Armour(record) is { } a ? ArmourPiece.Create(a, ArmourPiece.QualityOf(a, level), ArmourPiece.Graded(a, level)) : null;
        return _pieces[(record, level)] = piece;
    }

    public float Armour(Focus focus, string record, int level)
    {
        if (Piece(record, level) is not { } p) return float.MinValue;
        var w = Of(focus);
        var a = p.Data;
        float covered = 0;
        foreach (string part in Parts) covered += a.CoverageOf(part) * 0.01f * (part == ArmourData.ChestPartId ? 1.5f : 1);
        float protect = covered / (Parts.Length + 0.5f) * (0.5f * p.CutDefence + 0.35f * p.BluntDefence + 0.15f * MathF.Min(p.PierceDefence * 0.01f, 1));
        return w.Protect * protect * 2
            + w.Damage * Ln(a.DamageOutputMult) + w.Swing * Ln(p.CombatSpeed) + w.Dodge * Ln(a.DodgeMult) + w.Dexterity * Ln(a.DexterityMult) + w.Run * Ln(p.Athletics)
            + 0.01f * (w.Attack * a.CombatAttackBonus + w.Defence * a.CombatDefenceBonus + w.Unarmed * a.UnarmedBonus)
            + w.Aim * (Ln(a.RangedSkillMult) + 0.005f * a.PerceptionBonus) + w.Stealth * (Ln(p.Stealth) + 0.7f * Ln(a.AssassinationMult));
    }

    static float Ln(float factor) => MathF.Log(Math.Clamp(factor, 0.05f, 5));

    public WeaponInstance? Weapon(string record, string company, string material, float quality) => Combat.Weapon(record) is { IsUnarmed: false } w
        ? WeaponInstance.Create(quality, w, Combat.Manufacturer(company), Combat.WeaponMaterial(material), Combat.Constants) : null;

    public WeaponInstance? Weapon(ItemInstance item) => Weapon(item.Record, item.CompanyId, item.MaterialId, item.Level * 0.01f);

    public float Damage(CharacterCold cold, WeaponInstance weapon) => cold.Stats is { } s
        ? DamageFormulas.Packet(s.Stored(weapon.Skill), s.Stored(StatsEnumerated.Dexterity), s.Stored(StatsEnumerated.Strength), weapon, TargetKind.Human, null, 1, Combat.Constants).Sum : 0;

    float Fists(CharacterCold cold, float bonus) => cold.Stats is not { } s ? 0
        : DamageFormulas.UnarmedPacket(DamageFormulas.UnarmedRating(s.Stored(StatsEnumerated.MartialArts), bonus, 0, 1, 1), s.Stored(StatsEnumerated.Toughness),
            s.Stored(StatsEnumerated.Strength), cold.Fighter?.FistsItem, TargetKind.Human, null, 1, Combat.Constants).Sum;

    // How fast they swing it: a weapon that weighs more than their strength can take is slow
    public float Handling(CharacterCold cold, WeaponInstance weapon)
    {
        var c = data.Bodies.Constants;
        float over = MathF.Max(0, weapon.Stats.CombatWeight - (cold.Stats?.Stored(StatsEnumerated.Strength) ?? 0));
        float most = c.WeightStrengthDiffMax > 0 ? c.WeightStrengthDiffMax : 1;
        float raw = c.MinStrengthXpMult + Math.Clamp(over / MathF.Max(0.01f, c.WeightStrengthDiff1X), 0, most);
        return 1 - 0.5f * Math.Clamp(raw / most, 0, 1);
    }

    public float Weapon(Focus focus, CharacterCold cold, WeaponInstance weapon) =>
        Ln(Damage(cold, weapon) * Handling(cold, weapon) / 50) + 0.01f * (weapon.Stats.AttackMod + (focus == Focus.Protection ? 1.5f : 1) * weapon.Stats.DefenceMod)
        + 0.01f * (cold.Stats?.Stored(weapon.Skill) ?? 0);      // the kind they've trained with

    public float Crossbow(CharacterCold cold, string record, int level)
    {
        if (Combat.Crossbow(record) is not { } x || cold.Stats is not { } s) return float.MinValue;
        var stats = CrossbowInstance.Create(level * 0.01f, x, Combat.Constants, 1).Stats;
        float reload = RangedFormulas.ReloadTime(RangedFormulas.SkillBlend(s.Stored(StatsEnumerated.Crossbows), s.Stored(StatsEnumerated.Dexterity)), stats.ReloadMin, stats.ReloadMax);
        return Ln((stats.PierceMin + stats.PierceMax) / 2f * Math.Max(1, x.NumShots) / (reload + 1.5f) / 10) + 0.0001f * stats.Range - 0.05f * stats.AccuracyDeviation;
    }

    public Numbers Sum(CharacterCold cold, IEnumerable<ItemInstance> worn)
    {
        var pieces = new List<ArmourPiece>();
        WeaponInstance? weapon = null;
        float bolt = 0;
        foreach (var item in worn)
        {
            if (Piece(item.Record, item.Level) is { } piece) pieces.Add(piece);
            else if (Weapon(item) is { } w) weapon ??= w;
            else if (Combat.Crossbow(item.Record) is { } x)
            {
                var stats = CrossbowInstance.Create(item.Level * 0.01f, x, Combat.Constants, 1).Stats;
                bolt = (stats.PierceMin + stats.PierceMax) / 2f * Math.Max(1, x.NumShots);
            }
        }
        var all = pieces.ToArray();
        float protect = 0, most = 1, least = 1, output = 1, attack = 0;
        foreach (string part in Parts)
        {
            var (_, average, _, _) = ArmourStack.ForPart(all, part);
            protect += (average.CutReduction + average.BluntReduction) / 2;
        }
        foreach (var p in all)
        {
            most = MathF.Max(most, p.Athletics);
            least = MathF.Min(least, p.Athletics);
            output *= p.Data.DamageOutputMult;
            attack += p.Data.CombatAttackBonus;
        }
        return new Numbers(Parts.Length == 0 ? 0 : protect / Parts.Length, bolt > 0 ? bolt : (weapon is null ? Fists(cold, pieces.Sum(p => p.Data.UnarmedBonus)) : Damage(cold, weapon) * Handling(cold, weapon)) * output, attack + (weapon?.Stats.AttackMod ?? 0), most * least);
    }

    // What they're best at. Someone who can't fight yet is a worker
    public static Focus Auto(CharacterCold cold)
    {
        if (cold.Stats is not { } s) return Focus.Speed;
        float S(StatsEnumerated stat) => s.Stored(stat);
        float weapon = new[] { StatsEnumerated.Katanas, StatsEnumerated.Sabres, StatsEnumerated.Hackers, StatsEnumerated.HeavyWeapons, StatsEnumerated.Blunt, StatsEnumerated.Polearms }.Max(S);
        float melee = MathF.Max(S(StatsEnumerated.MeleeAttack), (S(StatsEnumerated.MeleeAttack) + weapon) / 2);
        float fists = S(StatsEnumerated.MartialArts), aim = S(StatsEnumerated.Crossbows), sneak = (S(StatsEnumerated.Stealth) + S(StatsEnumerated.Assassination)) / 2;
        float best = MathF.Max(MathF.Max(melee, S(StatsEnumerated.MeleeDefence)), MathF.Max(fists, MathF.Max(aim, sneak)));
        if (best < 15) return Focus.Speed;
        if (aim >= best) return Focus.Crossbow;
        if (fists >= best) return Focus.Fists;
        if (sneak >= best) return Focus.Stealth;
        return S(StatsEnumerated.MeleeDefence) + S(StatsEnumerated.Toughness) > S(StatsEnumerated.MeleeAttack) + S(StatsEnumerated.Dexterity) ? Focus.Protection : Focus.Damage;
    }

    public static float Level(CharacterCold cold) => cold.Stats is not { } s ? 0
        : (MathF.Max(s.Stored(StatsEnumerated.MartialArts), s.Stored(StatsEnumerated.MeleeAttack)) + MathF.Max(s.Stored(StatsEnumerated.Dodge), s.Stored(StatsEnumerated.MeleeDefence))
            + MathF.Max(s.Stored(StatsEnumerated.Dexterity), s.Stored(StatsEnumerated.Strength))) / 3;
}
