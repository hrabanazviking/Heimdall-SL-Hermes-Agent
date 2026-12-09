using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Heimdall.Core;
using Xunit;

namespace Heimdall.Core.Tests;

/// <summary>
/// HB-15 eyes, proven over real IPC against the simulated fixture
/// (the IpcContractTests pattern): census shaping, the bench/boat
/// sit-vs-vehicle distinction, the scene PNG's validity, the WYRD
/// place store's initial survey and its uuid diff on a changed
/// fixture, and turn_to. The real session is covered offline:
/// look_around before login answers honestly, like voice_info.
/// </summary>
public sealed class EyesTests : IDisposable
{
    private readonly string _cmdPath;
    private readonly IpcServer _server;
    private readonly string _placesDir;
    private readonly string? _oldPlaces;
    private readonly string? _oldCensus;

    public EyesTests()
    {
        _oldPlaces = Environment.GetEnvironmentVariable("HEIMDALL_PLACES_DIR");
        _oldCensus = Environment.GetEnvironmentVariable("HEIMDALL_SIM_CENSUS_FILE");
        _placesDir = Path.Combine(Path.GetTempPath(), "hplaces-" + Guid.NewGuid().ToString("N")[..8]);
        Environment.SetEnvironmentVariable("HEIMDALL_PLACES_DIR", _placesDir);
        Environment.SetEnvironmentVariable("HEIMDALL_SIM_CENSUS_FILE", null);
        var basePath = Path.Combine(Path.GetTempPath(), "hcore-" + Guid.NewGuid().ToString("N")[..8]);
        _cmdPath = basePath + ".sock";
        var session = new SimulatedSession();
        _server = new IpcServer(_cmdPath, basePath + ".sock.events", new CommandProcessor(session));
        session.EventEmitted += _server.Broadcast;
        _server.Start();
    }

    public void Dispose()
    {
        _server.Dispose();
        Environment.SetEnvironmentVariable("HEIMDALL_PLACES_DIR", _oldPlaces);
        Environment.SetEnvironmentVariable("HEIMDALL_SIM_CENSUS_FILE", _oldCensus);
    }

    private JsonObject Send(JsonObject command)
    {
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Connect(new UnixDomainSocketEndPoint(_cmdPath));
        socket.ReceiveTimeout = 10000;
        using var stream = new NetworkStream(socket, ownsSocket: true);
        using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        using var reader = new StreamReader(stream, Encoding.UTF8);
        writer.WriteLine(command.ToJsonString());
        return JsonNode.Parse(reader.ReadLine()!)!.AsObject();
    }

    private JsonObject Look(bool login = true)
    {
        if (login) Send(new JsonObject { ["id"] = "0", ["cmd"] = "login" });
        var reply = Send(new JsonObject { ["id"] = "1", ["cmd"] = "look_around" });
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        return reply["result"]!.AsObject();
    }

    [Fact]
    public void LookAroundBeforeLoginIsHonest()
    {
        var reply = Send(new JsonObject { ["id"] = "1", ["cmd"] = "look_around" });
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        Assert.False(reply["result"]!["available"]!.GetValue<bool>());
        Assert.Equal("not_logged_in", reply["result"]!["error"]!.GetValue<string>());
    }

    [Fact]
    public void CensusShapesFixtureWithBenchBoatDistinction()
    {
        var r = Look();
        Assert.True(r["available"]!.GetValue<bool>());
        Assert.Equal("Simulated Region", r["region"]!.GetValue<string>());
        Assert.Equal(4, r["objects"]!.AsArray().Count);
        Assert.Single(r["avatars"]!.AsArray());
        // The bench: a sit spot, and NOT a vehicle.
        var sits = r["sit_candidates"]!.AsArray();
        var bench = sits.Single(n => n!["name"]!.GetValue<string>() == "Wooden Bench")!;
        Assert.False(bench["is_vehicle_seat"]!.GetValue<bool>());
        var vehicles = r["vehicles"]!.AsArray();
        Assert.DoesNotContain(vehicles, n => n!["name"]!.GetValue<string>() == "Wooden Bench");
        // The boat: a vehicle, named confidence, with seats.
        var boat = Assert.Single(vehicles)!;
        Assert.Equal("Sailboat Windward", boat["name"]!.GetValue<string>());
        Assert.Equal("named", boat["confidence"]!.GetValue<string>());
        Assert.True(boat["has_seats"]!.GetValue<bool>());
        Assert.Contains("boat", boat["basis"]!.GetValue<string>());
        // The tower is a landmark and walkable; the boat is walkable too.
        Assert.Contains(r["landmarks"]!.AsArray(), n => n!["name"]!.GetValue<string>() == "Old Stone Tower");
        var walk = r["walkable_destinations"]!.AsArray();
        Assert.Contains(walk, n => n!["name"]!.GetValue<string>() == "Old Stone Tower");
        Assert.Contains(walk, n => n!["name"]!.GetValue<string>() == "Sailboat Windward");
        Assert.True(r["sit_data_available"]!.GetValue<bool>());
        Assert.False(r["truncated"]!.GetValue<bool>());
    }

    [Fact]
    public void ScenePictureIsAValidPngAndStoreGetsInitialSurvey()
    {
        var r = Look();
        var pic = r["scene_picture"]!;
        var path = pic["path"]!.GetValue<string>();
        Assert.True(File.Exists(path));
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(pic["size_bytes"]!.GetValue<long>(), bytes.Length);
        Assert.True(bytes.Length > 1000);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, bytes[..8]);
        Assert.Equal("IHDR", Encoding.ASCII.GetString(bytes, 12, 4));
        var w = (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
        var h = (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];
        Assert.Equal(1024, w); Assert.Equal(1024, h);
        var storePath = r["place_store"]!["path"]!.GetValue<string>();
        var store = JsonNode.Parse(File.ReadAllText(storePath))!.AsObject();
        Assert.Equal("Simulated Region", store["region"]!.GetValue<string>());
        Assert.Equal(1, store["visit_count"]!.GetValue<int>());
        var change = Assert.Single(store["changes"]!.AsArray())!;
        Assert.Equal("initial_survey", change["type"]!.GetValue<string>());
        Assert.Equal(4, change["new_objects"]!.AsArray().Count);
        Assert.Single(store["vehicles"]!.AsArray());
    }

    [Fact]
    public void SecondLookDiffsAChangedFixtureByUuid()
    {
        var censusFile = Path.Combine(Path.GetTempPath(), "hcensus-" + Guid.NewGuid().ToString("N")[..8] + ".json");
        Environment.SetEnvironmentVariable("HEIMDALL_SIM_CENSUS_FILE", censusFile);
        try
        {
            File.WriteAllText(censusFile, """
                {"objects":[
                  {"name":"Wooden Bench","uuid":"00000000-0000-0000-0000-0000000000e1","x":132,"y":128,"z":24,"sx":2,"sy":0.6,"sz":0.5,"sit":true,"sit_name":"sit","desc":"bench"},
                  {"name":"Sailboat Windward","uuid":"00000000-0000-0000-0000-0000000000e2","x":110,"y":140,"z":24,"sx":6,"sy":2,"sz":3,"sit":true,"sit_name":"sit","desc":"boat"}],
                 "avatars":[]}
                """);
            var first = Look();
            var storePath = first["place_store"]!["path"]!.GetValue<string>();
            // Bench moves 10 m east, the boat vanishes, a tower appears.
            File.WriteAllText(censusFile, """
                {"objects":[
                  {"name":"Wooden Bench","uuid":"00000000-0000-0000-0000-0000000000e1","x":142,"y":128,"z":24,"sx":2,"sy":0.6,"sz":0.5,"sit":true,"sit_name":"sit","desc":"bench"},
                  {"name":"Old Stone Tower","uuid":"00000000-0000-0000-0000-0000000000e3","x":150,"y":160,"z":26,"sx":8,"sy":8,"sz":20,"sit":false,"desc":"tower"}],
                 "avatars":[]}
                """);
            var second = Look();
            var change = second["place_store"]!["change"]!;
            Assert.Equal("update", change["type"]!.GetValue<string>());
            var added = Assert.Single(change["new_objects"]!.AsArray())!;
            Assert.Equal("Old Stone Tower", added["name"]!.GetValue<string>());
            var gone = Assert.Single(change["vanished_objects"]!.AsArray())!;
            Assert.Equal("Sailboat Windward", gone["name"]!.GetValue<string>());
            Assert.Equal("vehicle", gone["kind"]!.GetValue<string>());
            var moved = Assert.Single(change["moved_objects"]!.AsArray())!;
            Assert.Equal("Wooden Bench", moved["name"]!.GetValue<string>());
            var store = JsonNode.Parse(File.ReadAllText(storePath))!.AsObject();
            Assert.Equal(2, store["visit_count"]!.GetValue<int>());
            Assert.Equal(2, store["changes"]!.AsArray().Count);
        }
        finally { Environment.SetEnvironmentVariable("HEIMDALL_SIM_CENSUS_FILE", null); File.Delete(censusFile); }
    }

    [Fact]
    public void TurnToFacesTheTargetPoint()
    {
        Send(new JsonObject { ["id"] = "0", ["cmd"] = "login" });
        var reply = Send(new JsonObject { ["id"] = "1", ["cmd"] = "turn_to", ["x"] = 140.0, ["y"] = 128.0 });
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        Assert.True(reply["result"]!["turned"]!.GetValue<bool>());
        Assert.Equal(0.0, reply["result"]!["heading_deg"]!.GetValue<double>());
        var look = Look(login: false);
        Assert.Equal(0.0, look["heading_deg"]!.GetValue<double>());
    }

    [Fact]
    public void RealSessionLookAroundBeforeLoginIsHonest()
    {
        var config = new CoreConfig("/tmp/unused-cmd.sock", "/tmp/unused-cmd.sock.events",
            "https://login.agni.lindenlab.com/cgi-bin/login.cgi", null, null, null, "last", false);
        using var session = new SlSession(config);
        var processor = new CommandProcessor(session);
        var reply = processor.Handle(new JsonObject { ["id"] = "t", ["cmd"] = "look_around" });
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        Assert.False(reply["result"]!["available"]!.GetValue<bool>());
        Assert.Equal("not_logged_in", reply["result"]!["error"]!.GetValue<string>());
        Assert.False(reply["result"]!["simulated"]!.GetValue<bool>());
    }
}
