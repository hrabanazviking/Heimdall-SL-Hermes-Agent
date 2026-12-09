using System.Text.Json.Nodes;
using Heimdall.Core;
using Xunit;

namespace Heimdall.Core.Tests;

/// <summary>
/// HB-13 HUD slice on the simulated seat: dialog surfacing,
/// dialog_reply by index / by button text / with no pending dialog,
/// the hud_say verdict proof (say on channel 42 needs no new code),
/// folder_items fixture listing, and the notecard round-trip through
/// the real AssetNotecard decoder.
/// </summary>
public sealed class HudDialogTests
{
    private readonly SimulatedSession _session;
    private readonly CommandProcessor _processor;
    private readonly List<JsonObject> _events = new();

    public HudDialogTests()
    {
        _session = new SimulatedSession();
        _session.EventEmitted += e => { lock (_events) _events.Add(e); };
        _processor = new CommandProcessor(_session);
    }

    private JsonObject Handle(JsonObject wire) => _processor.Handle(wire);

    private JsonObject Cmd(string cmd, params (string, JsonNode?)[] extra)
    {
        var wire = new JsonObject { ["id"] = "t", ["cmd"] = cmd };
        foreach (var (k, v) in extra) wire[k] = v;
        return Handle(wire);
    }

    private void Login() => Assert.Equal("ok", Cmd("login")["status"]!.GetValue<string>());

    private void RaiseDialog()
    {
        var reply = Cmd("simulate_dialog",
            ("object_name", "Casual HUD"), ("owner_name", "Fixture Owner"),
            ("owner_uuid", "00000000-0000-0000-0000-0000000000f1"),
            ("object_uuid", "00000000-0000-0000-0000-0000000000f2"),
            ("channel", -1234), ("message", "Enable the HUD?"),
            ("buttons", new JsonArray("ON", "OFF")));
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
    }

    [Fact]
    public void SimulatedDialogSurfacesWithExactFields()
    {
        Login(); RaiseDialog();
        JsonObject? dlg = null;
        lock (_events) foreach (var e in _events)
            if (e["event"]!.GetValue<string>() == "ScriptDialogReceived") dlg = e;
        Assert.NotNull(dlg);
        Assert.Equal("Casual HUD", dlg!["object_name"]!.GetValue<string>());
        Assert.Equal("Fixture Owner", dlg["owner_name"]!.GetValue<string>());
        Assert.Equal("00000000-0000-0000-0000-0000000000f1", dlg["owner_uuid"]!.GetValue<string>());
        Assert.Equal("00000000-0000-0000-0000-0000000000f2", dlg["object_uuid"]!.GetValue<string>());
        Assert.Equal(-1234, dlg["channel"]!.GetValue<int>());
        Assert.Equal("Enable the HUD?", dlg["message"]!.GetValue<string>());
        var buttons = dlg["buttons"]!.AsArray().Select(b => b!.GetValue<string>()).ToList();
        Assert.Equal(new[] { "ON", "OFF" }, buttons);
        Assert.True(dlg["simulated"]!.GetValue<bool>());
    }

    [Fact]
    public void DialogReplyByIndexRecordsAndConsumes()
    {
        Login(); RaiseDialog();
        var reply = Cmd("dialog_reply", ("channel", -1234), ("button_index", 1));
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        Assert.True(reply["result"]!["replied"]!.GetValue<bool>());
        Assert.Equal("OFF", reply["result"]!["button_label"]!.GetValue<string>());
        var rec = Assert.Single(_session.DialogReplies);
        Assert.Equal((-1234, 1, "OFF", "00000000-0000-0000-0000-0000000000f2"), rec);
        // Consumed: a second reply finds no pending dialog.
        var again = Cmd("dialog_reply", ("channel", -1234), ("button_index", 0));
        Assert.Equal("error", again["status"]!.GetValue<string>());
        Assert.Equal("no_pending_dialog", again["error"]!.GetValue<string>());
    }

    [Fact]
    public void DialogReplyByButtonTextResolvesIndex()
    {
        Login(); RaiseDialog();
        var reply = Cmd("dialog_reply", ("channel", -1234), ("button_text", "ON"));
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        Assert.Equal(0, reply["result"]!["button_index"]!.GetValue<int>());
        Assert.Equal("ON", Assert.Single(_session.DialogReplies).ButtonLabel);
    }

    [Fact]
    public void DialogReplyWithUnmatchedButtonTextIsHonestError()
    {
        Login(); RaiseDialog();
        var reply = Cmd("dialog_reply", ("channel", -1234), ("button_text", "MAYBE"));
        Assert.Equal("error", reply["status"]!.GetValue<string>());
        Assert.Equal("button_text_not_found", reply["error"]!.GetValue<string>());
        Assert.Empty(_session.DialogReplies);
    }

    [Fact]
    public void DialogReplyWithNoPendingDialogIsHonestError()
    {
        Login();
        var reply = Cmd("dialog_reply", ("channel", -999), ("button_index", 0));
        Assert.Equal("error", reply["status"]!.GetValue<string>());
        Assert.Equal("no_pending_dialog", reply["error"]!.GetValue<string>());
    }

    [Fact]
    public void SayOnChannel42WorksOnSimulatedSeat()
    {
        // The hud_say verdict proof: say already carries arbitrary
        // channels end-to-end; no hud_say command was built.
        Login();
        var reply = Cmd("say", ("msg", "hud command"), ("channel", 42));
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        Assert.True(reply["result"]!["sent"]!.GetValue<bool>());
        JsonObject? heard = null;
        lock (_events) foreach (var e in _events)
            if (e["event"]!.GetValue<string>() == "ChatReceived") heard = e;
        Assert.NotNull(heard);
        Assert.Equal(42, heard!["channel"]!.GetValue<int>());
    }

    [Fact]
    public void FolderItemsListsFixtureItems()
    {
        Login();
        var reply = Cmd("folder_items", ("folder", "casual"));
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        var items = reply["result"]!["items"]!.AsArray();
        Assert.Equal(3, items.Count);
        var hud = items.Select(i => i!.AsObject()).Single(i => i["name"]!.GetValue<string>() == "Casual HUD");
        Assert.Equal("00000000-0000-0000-0000-0000000000c3", hud["uuid"]!.GetValue<string>());
        Assert.Equal("00000000-0000-0000-0000-0000000000d3", hud["asset_uuid"]!.GetValue<string>());
        Assert.Equal("Object", hud["asset_type"]!.GetValue<string>());
        Assert.Equal("Object", hud["inventory_type"]!.GetValue<string>());
        var missing = Cmd("folder_items", ("folder", "nope"));
        Assert.Equal("rlv_folder_not_found", missing["result"]!["error"]!.GetValue<string>());
    }

    [Fact]
    public void NotecardTextFixtureRoundTrips()
    {
        Login();
        var reply = Cmd("notecard_text", ("folder", "casual"), ("item", SimulatedSession.FixtureNotecardName));
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        Assert.Equal(SimulatedSession.FixtureNotecardText, reply["result"]!["body_text"]!.GetValue<string>());
        Assert.Equal(SimulatedSession.FixtureNotecardAssetUuid, reply["result"]!["asset_uuid"]!.GetValue<string>());
        Assert.NotNull(reply["result"]!["embedded_items"]);
        var byAsset = Cmd("notecard_text", ("asset_uuid", SimulatedSession.FixtureNotecardAssetUuid));
        Assert.Equal(SimulatedSession.FixtureNotecardText, byAsset["result"]!["body_text"]!.GetValue<string>());
        var notCard = Cmd("notecard_text", ("folder", "casual"), ("item", "Casual HUD"));
        Assert.Equal("not_a_notecard", notCard["result"]!["error"]!.GetValue<string>());
        var missing = Cmd("notecard_text", ("folder", "casual"), ("item", "No Such Card"));
        Assert.Equal("item_not_found", missing["result"]!["error"]!.GetValue<string>());
    }

    [Fact]
    public void NotecardCodecRoundTripsThroughRealDecoder()
    {
        var bytes = NotecardCodec.Encode("Line one.\nLine two.");
        var (body, embedded, error) = NotecardCodec.Decode(
            "00000000-0000-0000-0000-0000000000e9", bytes);
        Assert.Null(error);
        Assert.Equal("Line one.\nLine two.", body);
        Assert.Empty(embedded);
    }

    [Fact]
    public void RealSessionDialogReplyBeforeLoginIsNotLoggedIn()
    {
        var config = new CoreConfig("/tmp/unused2.sock", "/tmp/unused2.sock.events",
            "https://login.agni.lindenlab.com/cgi-bin/login.cgi", null, null, null, "last", false);
        using var real = new SlSession(config);
        var proc = new CommandProcessor(real);
        var reply = proc.Handle(new JsonObject { ["id"] = "t", ["cmd"] = "dialog_reply", ["channel"] = 1, ["button_index"] = 0 });
        Assert.Equal("error", reply["status"]!.GetValue<string>());
        Assert.Equal("no_pending_dialog", reply["error"]!.GetValue<string>());
        Assert.Equal("simulated_only", real.SimulateDialog("o", "n", "00000000-0000-0000-0000-0000000000f1",
            "00000000-0000-0000-0000-0000000000f2", 1, "m", new List<string>()));
    }
}
