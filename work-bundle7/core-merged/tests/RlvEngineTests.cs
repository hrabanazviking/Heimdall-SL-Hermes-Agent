using System.Text.Json.Nodes;
using Heimdall.Core;
using Xunit;

namespace Heimdall.Core.Tests;

/// <summary>
/// The RLV engine proven against a fake world: handshake, queries,
/// outfit tracking, restriction enforcement, and honest logging of
/// the unsupported — no grid, no session.
/// </summary>
public sealed class RlvEngineTests
{
    private sealed class FakeWorld : IRlvWorld
    {
        public readonly List<(string msg, int channel)> Replies = new();
        public readonly List<string> Worn = new();
        public readonly List<string> Sat = new();
        public int Stands;
        public readonly List<string> Teleports = new();

        public void ChatOnChannel(string message, int channel) => Replies.Add((message, channel));
        public string? WearFolder(string path)
        {
            if (path != "casual" && path != "formal/gown") return "rlv_folder_not_found";
            Worn.Add(path);
            return null;
        }
        public string? UnwearFolder(string path) => Worn.Remove(path) ? null : "rlv_folder_not_found";
        public List<string> ListOutfitPaths() => new() { "casual", "formal", "formal/gown" };
        public List<string> FolderChildren(string path) =>
            path == "" ? new List<string> { "casual", "formal" } :
            path == "formal" ? new List<string> { "gown" } : new List<string>();
        public string? WornItemFolder(string itemRef) => itemRef == "boots" ? "casual" : null;
        public void SitOn(string targetUuid) => Sat.Add(targetUuid);
        public void StandUp() => Stands++;
        public void TeleportOffer(string region, double x, double y, double z) => Teleports.Add(region);
    }

    private (RlvEngine engine, FakeWorld world, List<JsonObject> events) Make()
    {
        var world = new FakeWorld();
        var events = new List<JsonObject>();
        var engine = new RlvEngine(world, events.Add);
        return (engine, world, events);
    }

    [Fact]
    public void VersionNewHandshakeIsAnsweredOnTheQueriedChannel()
    {
        var (engine, world, _) = Make();
        Assert.True(engine.HandleOwnerSay("obj-1", "@versionnew=293847"));
        Assert.Single(world.Replies);
        Assert.Equal(293847, world.Replies[0].channel);
        Assert.StartsWith("RestrainedLove viewer v", world.Replies[0].msg);
    }

    [Fact]
    public void NonRlvOwnerSayIsIgnored()
    {
        var (engine, world, _) = Make();
        Assert.False(engine.HandleOwnerSay("obj-1", "just some object chatter"));
        Assert.Empty(world.Replies);
    }

    [Fact]
    public void AddOutfitThenGetOutfitReportsTheFolder()
    {
        var (engine, world, _) = Make();
        engine.HandleOwnerSay("obj-1", "@addoutfit:casual=force");
        Assert.Contains("casual", world.Worn);
        engine.HandleOwnerSay("obj-1", "@getoutfit=4242");
        Assert.Equal(("casual", 4242), world.Replies[^1]);
        engine.HandleOwnerSay("obj-1", "@remoutfit:casual=force");
        Assert.Empty(world.Worn);
    }

    [Fact]
    public void SitRestrictionBlocksForcedSit()
    {
        var (engine, world, _) = Make();
        var target = Guid.NewGuid().ToString();
        engine.HandleOwnerSay("obj-1", "@sit=add");
        engine.HandleOwnerSay("obj-1", $"@sit:{target}=force");
        Assert.Empty(world.Sat);
        engine.HandleOwnerSay("obj-1", "@sit=rem");
        engine.HandleOwnerSay("obj-1", $"@sit:{target}=force");
        Assert.Single(world.Sat);
        engine.HandleOwnerSay("obj-1", "@unsit=force");
        Assert.Equal(1, world.Stands);
    }

    [Fact]
    public void TeleportOfferParsesAndFires()
    {
        var (engine, world, _) = Make();
        engine.HandleOwnerSay("obj-1", "@tpto:Drywall/120/130/25=force");
        Assert.Equal(new[] { "Drywall" }, world.Teleports);
    }

    [Fact]
    public void GetInvAndFindFolderAnswerFromTheTree()
    {
        var (engine, world, _) = Make();
        engine.HandleOwnerSay("obj-1", "@getinv=777");
        Assert.Equal(("casual,formal", 777), world.Replies[^1]);
        engine.HandleOwnerSay("obj-1", "@findfolder:formal;gown=777");
        Assert.Equal(("formal/gown", 777), world.Replies[^1]);
        engine.HandleOwnerSay("obj-1", "@getpath:boots=777");
        Assert.Equal(("casual", 777), world.Replies[^1]);
    }

    [Fact]
    public void UnsupportedCommandsAreLoggedNeverSwallowed()
    {
        var (engine, _, events) = Make();
        engine.HandleOwnerSay("obj-1", "@detachallthis=force");
        var logged = events.Find(e => e["event"]?.GetValue<string>() == "RlvEvent");
        Assert.NotNull(logged);
        Assert.False(logged!["supported"]!.GetValue<bool>());
    }

    [Fact]
    public void SelfWearTracksForStatus()
    {
        var (engine, _, _) = Make();
        Assert.Null(engine.Wear("wear_outfit", "formal/gown"));
        var status = engine.Status();
        Assert.Equal("rlv", status["engine"]!.GetValue<string>());
        Assert.Contains("formal/gown",
            status["worn_outfits"]!.AsArray().Select(n => n!.GetValue<string>()));
    }
}
