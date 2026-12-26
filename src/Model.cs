using Meitou.Simulation;
using Meitou.Simulation.Network;

namespace Outfitter;

// What someone's gear should be best for. Auto: decided by their skills. Leave: their gear is never touched
public enum Focus : byte { Auto, Protection, Damage, Fists, Crossbow, Stealth, Speed, Leave }

public sealed record RefreshCommand : SimCommand, IPausedCommand;

public sealed record FocusCommand(ulong Who, Focus Focus) : SimCommand, IPausedCommand;

// Who: 0 for everyone. On false: stop, and everyone keeps what they have now
public sealed record GoCommand(ulong Who, bool On) : SimCommand, IPausedCommand;

sealed class RefreshCodec : ICommandCodec<RefreshCommand>
{
    public void Write(BinaryWriter writer, RefreshCommand command) { }
    public RefreshCommand Read(BinaryReader reader, long tick) => new() { Tick = tick };
}

sealed class FocusCodec : ICommandCodec<FocusCommand>
{
    public void Write(BinaryWriter writer, FocusCommand command)
    {
        writer.Write(command.Who);
        writer.Write((byte)command.Focus);
    }

    public FocusCommand Read(BinaryReader reader, long tick)
    {
        ulong who = reader.ReadUInt64();
        var focus = (Focus)reader.ReadByte();
        if (focus > Focus.Leave) throw new InvalidDataException("Unknown outfitter focus.");
        return new FocusCommand(who, focus) { Tick = tick };
    }
}

sealed class GoCodec : ICommandCodec<GoCommand>
{
    public void Write(BinaryWriter writer, GoCommand command)
    {
        writer.Write(command.Who);
        writer.Write(command.On);
    }

    public GoCommand Read(BinaryReader reader, long tick) => new(reader.ReadUInt64(), reader.ReadBoolean()) { Tick = tick };
}

// What the window shows, replaced whole. New: null when they already have the best. Tip: what to get next for this slot, "" for nothing
sealed record SlotView(string Slot, string Now, string? New, string From, string Tip);

sealed record Numbers(float Protection, float Damage, float Attack, float Run);

sealed record PersonView(ulong Id, string Name, Focus Picked, Focus Focus, IReadOnlyList<SlotView> Slots, Numbers Now, Numbers After, string Tip, string Doing)
{
    public int Changes => Slots.Count(s => s.New is not null);
}

sealed record OutfitView(IReadOnlyList<PersonView> People, int Left)
{
    public static readonly OutfitView Empty = new([], 0);
}

static class Names
{
    public static readonly (Focus Focus, string Name, string Tooltip)[] All =
    [
        (Focus.Auto, "Auto", "Decided by what they're best at"),
        (Focus.Protection, "Armour", "As much protection as possible, even if it slows them down"),
        (Focus.Damage, "Damage", "Hit hard and fast, with decent armour"),
        (Focus.Fists, "Fists", "Martial arts: dodging and punching. They put their weapon away"),
        (Focus.Crossbow, "Crossbow", "The best crossbow, and armour that doesn't spoil their aim"),
        (Focus.Stealth, "Stealth", "Gear that helps them sneak"),
        (Focus.Speed, "Speed", "Light gear for workers and runners"),
        (Focus.Leave, "Leave", "Never touch their gear, and nobody takes anything from them"),
    ];

    public static string Of(Focus focus) => All.First(f => f.Focus == focus).Name;
}
