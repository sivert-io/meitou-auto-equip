using Meitou.Game.Host.Input;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;

namespace Outfitter;

// Outfitter: finds the best gear you own for each person, and has them swap with each other or fetch it from your storage
public sealed class OutfitterMod : IMod
{
    public void Initialize(ModContext context)
    {
        context.RegisterCommand("outfitter.refresh", new RefreshCodec());
        context.RegisterCommand("outfitter.focus", new FocusCodec());
        context.RegisterCommand("outfitter.go", new GoCodec());
        context.AddSystem("outfitter", build => new OutfitSystem(build.Find<PopulationSystem>(), context.Folder), SystemAnchor.End);
        var window = new OutfitWindow(context);
        window.Register();
        context.AddFrame(window.Frame);
        context.AddKeyAction("open", "Open the outfitter", _ => window.Toggle(), Binding.Of(Key.Z));
    }
}
