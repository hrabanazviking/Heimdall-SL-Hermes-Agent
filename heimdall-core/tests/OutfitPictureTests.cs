using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Heimdall.Core;
using Xunit;

namespace Heimdall.Core.Tests;

/// <summary>
/// HB-12: outfit_picture proven over real Unix sockets against the
/// simulated session — the with-picture path decodes a REAL JPEG2000
/// fixture through the pinned AssetTexture road and lands a real PNG
/// on disk; the no-picture, unknown-folder and before-login paths
/// answer honestly; and every answer arrives inside the bound.
/// </summary>
public sealed class OutfitPictureTests : IDisposable
{
    private readonly string _cmdPath;
    private readonly string _evtPath;
    private readonly string _pictureDir;
    private readonly IpcServer _server;

    public OutfitPictureTests()
    {
        var basePath = Path.Combine(Path.GetTempPath(), "hcore-pic-" + Guid.NewGuid().ToString("N")[..8]);
        _cmdPath = basePath + ".sock";
        _evtPath = basePath + ".sock.events";
        _pictureDir = basePath + "-pictures";
        Environment.SetEnvironmentVariable("HEIMDALL_OUTFIT_PICTURE_DIR", _pictureDir);
        var session = new SimulatedSession();
        _server = new IpcServer(_cmdPath, _evtPath, new CommandProcessor(session));
        session.EventEmitted += _server.Broadcast;
        _server.Start();
    }

    public void Dispose() => _server.Dispose();

    private JsonObject SendCommand(JsonObject command)
    {
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Connect(new UnixDomainSocketEndPoint(_cmdPath));
        socket.ReceiveTimeout = 10000;
        using var stream = new NetworkStream(socket, ownsSocket: true);
        using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        using var reader = new StreamReader(stream, Encoding.UTF8);
        writer.WriteLine(command.ToJsonString());
        var reply = reader.ReadLine();
        Assert.NotNull(reply);
        return JsonNode.Parse(reply!)!.AsObject();
    }

    private void Login() =>
        SendCommand(new JsonObject { ["id"] = "0", ["cmd"] = "login" });

    [Fact]
    public void OutfitPictureWithPictureDecodesAndSavesARealPng()
    {
        Login();
        var reply = SendCommand(new JsonObject
        { ["id"] = "1", ["cmd"] = "outfit_picture", ["folder"] = "casual" });
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        var result = reply["result"]!;
        Assert.True(result["available"]!.GetValue<bool>());
        Assert.True(result["simulated"]!.GetValue<bool>());
        Assert.Equal("casual preview", result["item_name"]!.GetValue<string>());
        Assert.Equal("00000000-0000-0000-0000-0000000000c1", result["item_uuid"]!.GetValue<string>());
        Assert.Equal("png", result["format"]!.GetValue<string>());
        Assert.Equal(4, result["width"]!.GetValue<int>());
        Assert.Equal(4, result["height"]!.GetValue<int>());
        var path = result["saved_path"]!.GetValue<string>();
        Assert.EndsWith("casual.png", path);
        Assert.True(File.Exists(path));
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(bytes.Length, result["size_bytes"]!.GetValue<int>());
        // Real PNG magic, not a renamed JPEG2000.
        Assert.Equal(new byte[] { 137, 80, 78, 71 }, bytes[..4]);
    }

    [Fact]
    public void OutfitPictureNestedFolderUsesItsOwnSlug()
    {
        Login();
        var reply = SendCommand(new JsonObject
        { ["id"] = "1", ["cmd"] = "outfit_picture", ["folder"] = "formal/gown" });
        var result = reply["result"]!;
        Assert.True(result["available"]!.GetValue<bool>());
        Assert.EndsWith("formal-gown.png", result["saved_path"]!.GetValue<string>());
    }

    [Fact]
    public void OutfitPictureWithoutPictureIsHonest()
    {
        Login();
        var reply = SendCommand(new JsonObject
        { ["id"] = "1", ["cmd"] = "outfit_picture", ["folder"] = "formal" });
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        var result = reply["result"]!;
        Assert.False(result["available"]!.GetValue<bool>());
        Assert.Equal("no_picture_in_folder", result["error"]!.GetValue<string>());
        Assert.Null(result["saved_path"]);
    }

    [Fact]
    public void OutfitPictureUnknownFolderIsHonest()
    {
        Login();
        var reply = SendCommand(new JsonObject
        { ["id"] = "1", ["cmd"] = "outfit_picture", ["folder"] = "nope" });
        var result = reply["result"]!;
        Assert.False(result["available"]!.GetValue<bool>());
        Assert.Equal("rlv_folder_not_found", result["error"]!.GetValue<string>());
    }

    [Fact]
    public void OutfitPictureBeforeLoginIsHonest()
    {
        var reply = SendCommand(new JsonObject
        { ["id"] = "1", ["cmd"] = "outfit_picture", ["folder"] = "casual" });
        Assert.Equal("ok", reply["status"]!.GetValue<string>());
        Assert.False(reply["result"]!["available"]!.GetValue<bool>());
        Assert.Equal("not_logged_in", reply["result"]!["error"]!.GetValue<string>());
    }

    [Fact]
    public void OutfitPictureAnswersWithinTheBound()
    {
        Login();
        foreach (var folder in new[] { "casual", "formal", "nope" })
        {
            var sw = Stopwatch.StartNew();
            SendCommand(new JsonObject
            { ["id"] = "1", ["cmd"] = "outfit_picture", ["folder"] = folder });
            sw.Stop();
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5),
                $"outfit_picture({folder}) took {sw.Elapsed}");
        }
    }

    [Fact]
    public void PickPicturePrefersPreviewNamesAndAcceptsALoneImage()
    {
        var leaf = "heels7";
        var many = new List<PictureCandidate>
        {
            new("random texture", "i1", "a1", true),
            new("heels7 preview", "i2", "a2", true),
            new("shoe wearable", "i3", "a3", false),
        };
        Assert.Equal("i2", OutfitPictures.PickPicture(many, leaf)!.ItemUuid);
        var lone = new List<PictureCandidate> { new("whatever", "i9", "a9", true) };
        Assert.Equal("i9", OutfitPictures.PickPicture(lone, leaf)!.ItemUuid);
        var none = new List<PictureCandidate> { new("shoe", "i3", "a3", false) };
        Assert.Null(OutfitPictures.PickPicture(none, leaf));
        Assert.Equal("formal-gown", OutfitPictures.Slug("formal/gown"));
        Assert.Equal("heels-7", OutfitPictures.Slug("Heels 7!"));
    }

    [Fact]
    public void Jpeg2000FixtureDecodesThroughThePinnedDecoder()
    {
        // The fixture codestream is a real 4x4 JPEG2000 (generated
        // offline with Pillow/OpenJPEG; AssetTexture.Encode is not
        // used because it needs the SkiaSharp native library this
        // host lacks — Decode is the production direction and is
        // pure managed CoreJ2K).
        var j2c = Convert.FromBase64String("AAAADGpQICANCocKAAAAFGZ0eXBqcDIgAAAAAGpwMiAAAAAtanAyaAAAABZpaGRyAAAABAAAAAQAAwcHAAAAAAAPY29scgEAAAAAABAAAADdanAyY/9P/1EALwAAAAAABAAAAAQAAAAAAAAAAAAAAAQAAAAEAAAAAAAAAAAAAwcBAQcBAQcBAf9SAAwAAAABAAIEBAAB/1wACkBASEhQSEhQ/2QAJQABQ3JlYXRlZCBieSBPcGVuSlBFRyB2ZXJzaW9uIDIuNS40/5AACgAAAAAAXwAB/5PD5wIJw+cCAsPnBAF/wfOBj7QIAwMfwPkAw+oCAAMDH8HzgY+0DAYG/3/A+QHD6gQADP9fCzxjP8B8IcHzgwAM/38LPGLA+QFD6gMADgoMGD//2Q==");
        Assert.True(OutfitPictures.TryDecodeToPng(j2c,
            out var png, out var w, out var h, out var error), error);
        Assert.Equal(4, w); Assert.Equal(4, h);
        Assert.Equal(new byte[] { 137, 80, 78, 71 }, png[..4]);
        Assert.False(OutfitPictures.TryDecodeToPng(new byte[] { 1, 2, 3 },
            out _, out _, out _, out var badError));
        Assert.False(string.IsNullOrEmpty(badError));
    }
}
