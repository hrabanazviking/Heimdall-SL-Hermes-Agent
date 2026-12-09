using System.Text.Json.Nodes;
using Heimdall.Core;
using Xunit;

namespace Heimdall.Core.Tests;

/// <summary>
/// Bundle 7 (C# side): inventory_walk, object_contents, the
/// outfit_picture folder/object sources, self_profile/profile_read,
/// worn_state, and the feed kind stamps — all against the simulated
/// fixture session through the real CommandProcessor, with the
/// picture paths landing real PNGs on disk via the pinned decoder.
/// </summary>
public sealed class Bundle7Tests : IDisposable
{
    private readonly SimulatedSession _session = new();
    private readonly CommandProcessor _processor;
    private readonly List<JsonObject> _events = new();

    public Bundle7Tests()
    {
        _processor = new CommandProcessor(_session);
        _session.EventEmitted += e => { lock (_events) _events.Add(e); };
        _processor.Handle(new JsonObject { ["id"] = "0", ["cmd"] = "login" });
    }

    public void Dispose() => _session.Dispose();

    private JsonObject Cmd(string cmd, params (string, JsonNode?)[] extra)
    {
        var wire = new JsonObject { ["id"] = "t", ["cmd"] = cmd };
        foreach (var (k, v) in extra) wire[k] = v;
        return _processor.Handle(wire);
    }

    private JsonObject Result(string cmd, params (string, JsonNode?)[] extra)
    {
        var reply = Cmd(cmd, extra);
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        return reply["result"]!.AsObject();
    }

    private JsonObject LastEvent(string name)
    {
        lock (_events)
            return _events.Last(e => e["event"]!.GetValue<string>() == name);
    }

    [Fact]
    public void WalkEnumeratesBeyondRlvAndFindsPhotoAlbum()
    {
        var result = Result("inventory_walk");
        Assert.True(result["simulated"]!.GetValue<bool>());
        Assert.Null(result["error"]);
        var folders = result["folders"]!.AsArray().Select(f => f!.AsObject()).ToList();
        var album = folders.Single(f => f["path"]!.GetValue<string>() == "Photo Album");
        Assert.False(string.IsNullOrEmpty(album["uuid"]!.GetValue<string>()));
        var items = album["items"]!.AsArray().Select(i => i!.AsObject()).ToList();
        var photo = items.Single(i => i["name"]!.GetValue<string>() == "album photo");
        Assert.Equal(SimulatedSession.AlbumTextureItemUuid, photo["item_uuid"]!.GetValue<string>());
        Assert.Equal(SimulatedSession.AlbumTextureAssetUuid, photo["asset_uuid"]!.GetValue<string>());
        Assert.Equal("Texture", photo["asset_type"]!.GetValue<string>());
        // The #RLV tree is part of the same full walk.
        Assert.Contains(folders, f => f["path"]!.GetValue<string>() == "#RLV/casual");
        Assert.Contains(folders, f => f["path"]!.GetValue<string>() == "#RLV/formal/gown");
        Assert.Equal(7, result["item_count"]!.GetValue<int>());
    }

    [Fact]
    public void ObjectContentsListsTheFixtureObjectsContents()
    {
        var result = Result("object_contents",
            ("folder", "Photo Album"), ("item", "Picture Box"));
        Assert.Null(result["error"]);
        Assert.Equal("Picture Box", result["object_name"]!.GetValue<string>());
        Assert.Equal(SimulatedSession.PictureBoxItemUuid, result["object_item_uuid"]!.GetValue<string>());
        var contents = result["contents"]!.AsArray().Select(c => c!.AsObject()).ToList();
        var tex = contents.Single(c => c["name"]!.GetValue<string>() == "box texture");
        Assert.Equal(SimulatedSession.BoxTextureAssetUuid, tex["asset_uuid"]!.GetValue<string>());
        Assert.Equal("Texture", tex["asset_type"]!.GetValue<string>());
        Assert.Contains(contents, c => c["name"]!.GetValue<string>() == "box note");
        // By UUID resolves the same object.
        var byUuid = Result("object_contents", ("item_uuid", SimulatedSession.PictureBoxItemUuid));
        Assert.Equal(2, byUuid["content_count"]!.GetValue<int>());
    }

    [Fact]
    public void ObjectContentsUnknownItemIsHonest()
    {
        var result = Result("object_contents", ("item_uuid", "99999999-9999-9999-9999-999999999999"));
        Assert.Equal("item_not_found", result["error"]!.GetValue<string>());
        Assert.Equal(0, result["contents"]!.AsArray().Count);
    }

    [Fact]
    public void OutfitPictureFromPhotoAlbumFolderSavesARealPng()
    {
        var result = Result("outfit_picture",
            ("source", "folder"), ("folder", "Photo Album"));
        Assert.True(result["available"]!.GetValue<bool>());
        Assert.Equal("album photo", result["item_name"]!.GetValue<string>());
        Assert.Equal("png", result["format"]!.GetValue<string>());
        var path = result["saved_path"]!.GetValue<string>();
        Assert.EndsWith("photo-album.png", path);
        Assert.True(File.Exists(path));
        Assert.Equal(new byte[] { 137, 80, 78, 71 }, File.ReadAllBytes(path)[..4]);
    }

    [Fact]
    public void OutfitPictureFromInsideAnObjectSavesARealPng()
    {
        var result = Result("outfit_picture",
            ("source", "object"), ("folder", "Photo Album"), ("item", "Picture Box"));
        Assert.True(result["available"]!.GetValue<bool>());
        Assert.Equal("box texture", result["item_name"]!.GetValue<string>());
        Assert.Equal("object", result["source"]!.GetValue<string>());
        Assert.Equal("Picture Box", result["source_object"]!.GetValue<string>());
        var path = result["saved_path"]!.GetValue<string>();
        Assert.EndsWith("picture-box.png", path);
        Assert.True(File.Exists(path));
        Assert.Equal(new byte[] { 137, 80, 78, 71 }, File.ReadAllBytes(path)[..4]);
    }

    [Fact]
    public void OutfitPictureLegacyRlvPathStillWorks()
    {
        var result = Result("outfit_picture", ("folder", "casual"));
        Assert.True(result["available"]!.GetValue<bool>());
        Assert.Equal("casual preview", result["item_name"]!.GetValue<string>());
    }

    [Fact]
    public void SelfProfileReturnsBothSectionsAndFullPicks()
    {
        var result = Result("self_profile");
        Assert.Null(result["error"]);
        Assert.Equal("Fixture second-life about text.", result["about_text"]!.GetValue<string>());
        Assert.Equal("Fixture first-life text.", result["first_life_text"]!.GetValue<string>());
        Assert.False(string.IsNullOrEmpty(result["profile_image_uuid"]!.GetValue<string>()));
        Assert.False(string.IsNullOrEmpty(result["profile_url"]!.GetValue<string>()));
        Assert.False(string.IsNullOrEmpty(result["partner_uuid"]!.GetValue<string>()));
        var picks = result["picks"]!.AsArray().Select(p => p!.AsObject()).ToList();
        Assert.Equal(2, picks.Count);
        var home = picks.Single(p => p["name"]!.GetValue<string>() == "Fixture Home");
        Assert.Equal("A quiet fixture parcel.", home["description"]!.GetValue<string>());
        Assert.False(string.IsNullOrEmpty(home["snapshot_uuid"]!.GetValue<string>()));
        Assert.Contains("Simulated Region", home["location"]!.GetValue<string>());
    }

    [Fact]
    public void ProfileReadReturnsTheNamedAvatarAndHonestMisses()
    {
        var result = Result("profile_read", ("uuid", SimulatedSession.ResidentUuid));
        Assert.Null(result["error"]);
        Assert.Equal("Fixture resident about.", result["about_text"]!.GetValue<string>());
        Assert.Equal("Fixture resident first life.", result["first_life_text"]!.GetValue<string>());
        Assert.Single(result["picks"]!.AsArray());
        var missing = Result("profile_read", ("uuid", "99999999-9999-9999-9999-999999999999"));
        Assert.Equal("profile_not_found", missing["error"]!.GetValue<string>());
        var bad = Result("profile_read", ("uuid", "not-a-uuid"));
        Assert.Equal("invalid_uuid", bad["error"]!.GetValue<string>());
    }

    [Fact]
    public void WornStateReturnsTheFixtureSet()
    {
        var result = Result("worn_state");
        Assert.Null(result["error"]);
        Assert.Equal("Simulated Agent", result["avatar"]!.GetValue<string>());
        Assert.False(string.IsNullOrEmpty(result["as_of"]!.GetValue<string>()));
        var worn = result["worn"]!.AsArray().Select(w => w!.AsObject()).ToList();
        Assert.Equal(3, worn.Count);
        var shirt = worn.Single(w => w["name"]!.GetValue<string>() == "Fixture Shirt");
        Assert.Equal("wearable", shirt["kind"]!.GetValue<string>());
        Assert.Equal("Shirt", shirt["wearable_type"]!.GetValue<string>());
        Assert.False(string.IsNullOrEmpty(shirt["item_uuid"]!.GetValue<string>()));
        var hud = worn.Single(w => w["name"]!.GetValue<string>() == "Fixture HUD");
        Assert.Equal("attachment", hud["kind"]!.GetValue<string>());
        Assert.Equal("HUD Top Left", hud["attach_point"]!.GetValue<string>());
    }

    [Fact]
    public void ChatEventsCarryKindStamps()
    {
        _session.SendChat("hello", 0, "normal");
        var avatar = LastEvent("ChatReceived");
        Assert.Equal("avatar", avatar["source_kind"]!.GetValue<string>());
        Assert.Equal(SimulatedSession.ResidentUuid, avatar["speaker_uuid"]!.GetValue<string>());
        Assert.Equal("Simulated Resident", avatar["username"]!.GetValue<string>());
        Assert.Equal("Simulated Resident", avatar["display_name"]!.GetValue<string>());
        Assert.True(avatar["simulated"]!.GetValue<bool>());
        Assert.Null(avatar["source_uuid_scope"]);

        _session.ChatOnChannel("own words", 0);
        var self = LastEvent("ChatReceived");
        Assert.Equal("self", self["source_kind"]!.GetValue<string>());

        _session.SimulateSystemChat("grid notice");
        var system = LastEvent("ChatReceived");
        Assert.Equal("system", system["source_kind"]!.GetValue<string>());
    }

    [Fact]
    public void ObjectChatDistinguishesWornFromWorldAndStampsSessionScope()
    {
        var ownUuid = "10000000-0000-0000-0000-000000000071";
        _session.SimulateObjectChat("Fixture HUD", ownUuid, _session.AgentUuid!, "hud speaking");
        var worn = LastEvent("ChatReceived");
        Assert.Equal("object_worn", worn["source_kind"]!.GetValue<string>());
        Assert.Equal("session", worn["source_uuid_scope"]!.GetValue<string>());
        Assert.Equal(ownUuid, worn["speaker_uuid"]!.GetValue<string>());
        Assert.Equal("Fixture HUD", worn["username"]!.GetValue<string>());

        _session.SimulateObjectChat("Stranger Object", "10000000-0000-0000-0000-000000000072",
            "10000000-0000-0000-0000-000000000073", "world speaking");
        var world = LastEvent("ChatReceived");
        Assert.Equal("object_world", world["source_kind"]!.GetValue<string>());
        Assert.Equal("session", world["source_uuid_scope"]!.GetValue<string>());
    }

    [Fact]
    public void ImEventsCarryKindStamps()
    {
        _session.SimulateIncomingIM("Simulated Resident", SimulatedSession.ResidentUuid, "hi there");
        var im = LastEvent("IMReceived");
        Assert.Equal("avatar", im["source_kind"]!.GetValue<string>());
        Assert.Equal(SimulatedSession.ResidentUuid, im["speaker_uuid"]!.GetValue<string>());
        Assert.Equal("Simulated Resident", im["display_name"]!.GetValue<string>());
    }

    [Fact]
    public void ClassifierNeverGuessesUnknownIntoAvatar()
    {
        Assert.Equal("unknown", EventKinds.ClassifyChat("SomethingElse", "x", "y", "z"));
        Assert.Equal("system", EventKinds.ClassifyChat("System", "x", "y", "z"));
        Assert.Equal("object_world", EventKinds.ClassifyChat("Object", "o", "other", "self"));
        Assert.Equal("object_worn", EventKinds.ClassifyChat("Object", "o", "self", "self"));
    }
}
