using Meitou.Game.Host.Input;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;

namespace AutoEquip;

// Auto Equip: finds the best gear you own for each person, and has them swap with each other or fetch it from your storage
// It was called Outfitter before 0.2.0. The mod id and the names below stay the same, so saves keep what people picked
public sealed class AutoEquipMod : IMod
{
    public void Initialize(ModContext context)
    {
        Look.Warm();
        context.RegisterCommand("outfitter.refresh", new RefreshCodec());
        context.RegisterCommand("outfitter.focus", new FocusCodec());
        context.RegisterCommand("outfitter.go", new GoCodec());
        context.RegisterSnapshotExtra("outfitter.view", new SharedCodec<OutfitView>());
        context.AddSystem("outfitter", build =>
        {
            var population = build.Find<PopulationSystem>();
            return new OutfitClans(() => new OutfitSystem(population, context.Folder));
        }, SystemAnchor.End);
        context.AddFrame(frame => OutfitSystem.Receive(frame.Snapshot));
        var window = new OutfitWindow(context);
        window.Register();
        context.AddFrame(window.Frame);
        context.AddKeyAction("open", "Open Auto Equip", _ => window.Toggle(), Binding.Of(Key.Z));
    }
}
