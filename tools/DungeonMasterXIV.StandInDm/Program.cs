using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Relay;
using DungeonMasterXIV.Scenes;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

// Hosts a session as the DM, with the NPCs from a saved campaign, so that one person can test the player side in the
// game. It only ever reads the campaign, and talks only to a relay that it starts itself and only this machine can reach.
const int Port = 47811;
if (args.Contains("--help"))
{
    Console.WriteLine("usage: [--demo] [--campaign <file>] | --selftest");
    return 0;
}

string? Option(string name) => Array.IndexOf(args, name) is var at and >= 0 && at + 1 < args.Length ? args[at + 1] : null;
var selfTest = args.Contains("--selftest");
Environment.SetEnvironmentVariable("Logging__LogLevel__Default", "Warning");
await using var relay = RelayApp.Build(new RelayOptions { Port = selfTest ? 0 : Port, UseTls = false, LoopbackOnly = true });

// The DM connects by this name and players by number, which tells their connections apart.
relay.Use((context, next) =>
{
    if (context.Request.Host.Host == "localhost")
    {
        CuttableLink.Cut = context.Abort;
    }

    return next(context);
});
try
{
    await relay.StartAsync();
}
catch (IOException)
{
    Console.WriteLine($"Port {Port} is taken. Another stand-in DM is probably still running.");
    return 1;
}

var address = $"ws://127.0.0.1:{RelayApp.BoundPort(relay)}{RelayEndpoint.SessionPath}";
if (selfTest)
{
    var result = SelfTest.Run(address);
    await relay.StopAsync();
    return result;
}

var saved = Saved.Read(Option("--campaign"));
if (saved is null)
{
    Console.WriteLine("No saved campaign has NPCs in it. Host one in the game, place an NPC, end the session, and run this again.");
    return 1;
}

using var dm = new Client(address.Replace("127.0.0.1", "localhost"), "Stand-in DM");
dm.Session.StartHosting();
if (!dm.Session.Scene.Restore(saved))
{
    Console.WriteLine("Could not load the NPCs.");
    return 1;
}

Console.WriteLine($"{dm.Session.Scene.Npcs.Count} NPC(s) loaded. These ids are the game's own:");
foreach (var npc in dm.Session.Scene.Npcs)
{
    var place = npc.Place;
    Console.WriteLine(
        $"  {(npc.Name.Length > 0 ? npc.Name : "(no name)")}: world {place.World}, zone {place.Zone}, instance {place.Instance}, "
        + $"ward {place.Ward?.ToString(CultureInfo.InvariantCulture) ?? "none"}, house {place.House?.ToString(CultureInfo.InvariantCulture) ?? "none"}, "
        + $"at x {npc.X:0.0}, height {npc.Y:0.0}, z {npc.Z:0.0}");
}
var typed = new ConcurrentQueue<string>();
new Thread(() => { while (Console.ReadLine() is { } line) typed.Enqueue(line); }) { IsBackground = true }.Start();

var shown = false;
var demo = args.Contains("--demo") ? Demo.Steps(dm) : [];
var step = 0;
var demoWait = 0.0;
if (demo.Count == 0)
{
    Commands.Help();
}
else
{
    Console.WriteLine("The demo runs once, from the moment the player is let in. They should see:");
    for (var i = 0; i < demo.Count; i++)
    {
        Console.WriteLine($"  {i + 1}. {demo[i].Say}");
    }
}

// The relay's web host takes over Ctrl+C and stop requests, so this has to listen to it.
var stopping = relay.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
while (!stopping.IsCancellationRequested)
{
    dm.Tick();
    var host = dm.Session.Host;
    if (!shown && host.Phase == HostingPhase.Hosting)
    {
        shown = true;
        Console.WriteLine($"\nRELAY ADDRESS: {address}\nSESSION CODE: {host.Code!.Value.ToDisplayString()}\n");
    }

    if (host.Phase == HostingPhase.Failed)
    {
        Console.WriteLine($"Hosting failed: {SessionFailureMessage.For(host.Failure)}");
        return 1;
    }

    foreach (var request in dm.Session.Admissions.Pending.ToList())
    {
        Console.WriteLine($"Letting in {request.DisplayName.Value} ({request.PeerCode}). Their plugin {(request.SupportsNpcs ? "can" : "can NOT")} show NPCs.");
        dm.Session.Admit(request.PeerCode);
    }

    if (step < demo.Count && dm.Session.Audience.Recipients.Count > 0 && (demoWait -= Client.Step.TotalSeconds) <= 0)
    {
        demo[step].Do();
        demoWait = demo[step].Wait;
        Console.WriteLine($"demo {++step}: {demo[step - 1].Say}");
    }

    while (typed.TryDequeue(out var line))
    {
        try { if (!Commands.Run(dm, line)) { dm.End(); await relay.StopAsync(); return 0; } }
        catch (Exception wrong) when (wrong is FormatException or ArgumentException or IndexOutOfRangeException) { Console.WriteLine("Didn't understand that. Type help."); }
    }

    Thread.Sleep(Client.Step);
}

dm.End();
await relay.StopAsync();
return 0;

sealed class Quiet : ISessionTransportLog
{
    public void Information(string message) { }
    public void Warning(string message) => Console.WriteLine($"  [link] {message}");
    public void Warning(Exception exception, string message) => Console.WriteLine($"  [link] {message}");
}

/// <summary>The real transport, with a link that can be cut and kept down.</summary>
sealed class CuttableLink : ISessionTransport, IDisposable
{
    private readonly WebSocketSessionTransport _inner = new(new Quiet());
    /// <summary>Breaks the DM's connection at the relay without a goodbye, as a lost network would.</summary>
    public static Action? Cut { get; set; }
    public bool Down { get; private set; }
    public bool IsConnected => !Down && _inner.IsConnected;
    public bool IsReadyToSend => !Down && _inner.IsReadyToSend;
    public event Action<SessionFailure>? Failed { add => _inner.Failed += value; remove => _inner.Failed -= value; }
    public event Action<byte[]>? Received { add => _inner.Received += value; remove => _inner.Received -= value; }
    public void Connect(Uri relay) { if (!Down) _inner.Connect(relay); }
    public void Disconnect() => _inner.Disconnect();
    public void Send(byte[] envelope) { if (!Down) _inner.Send(envelope); }
    public void Drop() { Down = true; Cut?.Invoke(); }
    public void Restore() => Down = false;
    public void Dispose() => _inner.Dispose();
}

sealed class Client : IDisposable
{
    public static readonly TimeSpan Step = TimeSpan.FromMilliseconds(50);
    private long _last = Environment.TickCount64;
    public CuttableLink Link { get; } = new();
    public SessionCoordinator Session { get; }

    public Client(string relay, string name)
    {
        DisplayName.TryParse(name, out var own);
        Session = new SessionCoordinator(Link, () => relay, GraceWindow.Default, new Quiet(), new SessionCapabilities(HostDisplayName: () => own));
    }

    public void Tick()
    {
        var now = Environment.TickCount64;
        Session.Tick(TimeSpan.FromMilliseconds(now - _last), DateTimeOffset.UtcNow);
        _last = now;
    }

    public void End()
    {
        if (Session.InAHostedSession) Session.StopHosting(DateTimeOffset.UtcNow);
        for (var i = 0; i < 10; i++) { Tick(); Thread.Sleep(Step); }
    }

    public void Dispose() => Link.Dispose();
}

static class Saved
{
    public static Scene? Read(string? file)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] launchers =
        [
            Path.Combine(home, "Library", "Application Support", "XIV on Mac"),
            Path.Combine(home, ".xlcore"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher"),
        ];
        var files = file is not null ? [file] : launchers
            .Select(launcher => Path.Combine(launcher, "pluginConfigs", "DungeonMasterXIV"))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.GetFiles(folder, "campaign-*.json"));
        return files.OrderByDescending(File.GetLastWriteTimeUtc).Select(One).FirstOrDefault(scene => scene is { Npcs.Count: > 0 });
    }

    private static Scene? One(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var document = JsonDocument.Parse(stream);
            return document.RootElement.GetProperty("Campaign").TryGetProperty("Scene", out var saved)
                && saved.ValueKind == JsonValueKind.Object
                && SceneFile.TryLoad(saved, out var scene) ? scene : null;
        }
        catch (Exception wrong) when (wrong is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Console.WriteLine($"Skipped a campaign file that could not be read: {wrong.Message}");
            return null;
        }
    }
}

static class Commands
{
    public static void Help() => Console.WriteLine("""
        Commands (n is the number from "list"):
          list                  add n               remove n
          move n <north|south|east|west|up|down> [yalms]
          turn n <degrees>      size n <0.25-4>     rename n [new name]
          hide n                reveal n            flood n   (100 quick moves, ending 2 yalms east)
          drop                  restore             (cut and restore the DM's connection)
          end   (end the session, stay open)        quit      help
        """);

    public static bool Run(Client dm, string line)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return true;
        var scene = dm.Session.Scene;
        SceneNpc Npc() => scene.Npcs[int.Parse(words[1], CultureInfo.InvariantCulture) - 1];
        float Number(int at) => float.Parse(words[at], CultureInfo.InvariantCulture);
        void Report(bool worked) => Console.WriteLine(worked ? "ok" : "nothing changed (refused, or already so)");
        switch (words[0].ToLowerInvariant())
        {
            case "list":
                for (var i = 0; i < scene.Npcs.Count; i++)
                {
                    var n = scene.Npcs[i];
                    Console.WriteLine($"{i + 1}. {(n.Name.Length > 0 ? n.Name : "(no name)")} zone {n.Place.Zone} at {n.X:0.0}, {n.Y:0.0}, {n.Z:0.0} facing {n.Facing * 180 / MathF.PI:0} size {n.Size:0.00}{(n.Hidden ? " HIDDEN" : "")}");
                }
                foreach (var p in dm.Session.Audience.Recipients) Console.WriteLine($"player: {p.DisplayName.Value}, shows NPCs: {dm.Session.Audience.SupportsNpcs(p.PeerCode)}");
                break;
            case "add": Report(scene.Add(Npc().At(Npc().Position + new Vector3(2, 0, 0))) is not null); break;
            case "remove": Report(scene.Remove(Npc().Id)); break;
            case "move":
                var by = (words.Length > 3 ? Number(3) : 1f) * words[2].ToLowerInvariant() switch
                {
                    "north" => -Vector3.UnitZ, "south" => Vector3.UnitZ, "east" => Vector3.UnitX, "west" => -Vector3.UnitX,
                    "up" => Vector3.UnitY, "down" => -Vector3.UnitY, _ => throw new FormatException(),
                };
                Report(scene.Change(Npc().Id, n => n.At(n.Position + by)));
                break;
            case "turn": var turn = Number(2) * MathF.PI / 180; Report(scene.Change(Npc().Id, n => n with { Facing = Scene.Turned(n.Facing + turn) })); break;
            case "size": var size = Number(2); Report(scene.Change(Npc().Id, n => n with { Size = size })); break;
            case "hide": Report(scene.Change(Npc().Id, n => n with { Hidden = true })); break;
            case "reveal": Report(scene.Change(Npc().Id, n => n with { Hidden = false })); break;
            case "rename":
                var name = Scene.CleanName(string.Join(' ', words.Skip(2)));
                Report(name is not null && scene.Change(Npc().Id, n => n with { Name = name }));
                break;
            case "flood": Flood(dm, Npc().Id); Console.WriteLine("ok"); break;
            case "drop": dm.Link.Drop(); Console.WriteLine("Link cut. Players should keep the NPCs. The session ends if you wait too long."); break;
            case "restore": dm.Link.Restore(); Console.WriteLine("Reconnecting."); break;
            case "end": dm.End(); Console.WriteLine("Session ended."); break;
            case "quit": return false;
            default: Help(); break;
        }

        return true;
    }

    public static Guid Combatant(Client dm, string name) => dm.Session.Fight.Current!.Combatants.Single(c => c.Name == name).Id;

    /// <summary>Starts with the goblins at the top in order, and everyone else after them.</summary>
    public static void StartFight(Client dm)
    {
        var fight = dm.Session.Fight;
        foreach (var combatant in fight.Current!.Combatants.ToList())
        {
            fight.SetNumber(combatant.Id, combatant.CharacterOf is null ? 30 - combatant.NameNumber : 1);
        }

        fight.Start();
    }

    public static void Flood(Client dm, Guid id)
    {
        for (var i = 0; i < 100; i++)
        {
            dm.Session.Scene.Change(id, n => n.At(n.Position + new Vector3(0.02f, 0, 0)));
            dm.Tick();
            Thread.Sleep(10);
        }
    }
}

static class Demo
{
    /// <summary>What to do, what the player should then see, and how many seconds to leave for looking.</summary>
    public static IReadOnlyList<(Action Do, string Say, double Wait)> Steps(Client dm)
    {
        var scene = dm.Session.Scene;
        var before = scene.Npcs.FirstOrDefault(n => !n.Hidden) ?? scene.Npcs[0];
        void Set(Func<SceneNpc, SceneNpc> change) => scene.Change(before.Id, change);
        return
        [
            (() => Set(n => n with { Hidden = false }), "the NPC is where you placed it", 8),
            (() => Set(n => n.At(n.Position + new Vector3(2, 0, 0))), "it moves 2 yalms east", 4),
            (() => Set(n => n with { Facing = Scene.Turned(n.Facing + MathF.PI) }), "it turns around", 4),
            (() => Set(n => n with { Size = 2f }), "it is at size 2", 4),
            (() => Set(n => n with { Name = "Old Grey" }), "its name is Old Grey", 4),
            (() => Set(n => n with { Hidden = true }), "it is gone completely, name too", 6),
            (() => Set(n => n.At(before.Position)), "still nothing, though it was moved while hidden", 5),
            (() => Set(n => n with { Hidden = false }), "it is back, at its first spot", 5),
            (() => Commands.Flood(dm, before.Id), "it slides 2 yalms east", 4),
            (() => dm.Link.Drop(), "it stays, though the DM has lost connection", 6),
            (() => { Set(n => n with { Size = 1f }); dm.Link.Restore(); }, "it is at size 1 once the DM has reconnected", 10),
            (() => scene.Remove(before.Id), "it is gone", 5),
            (() => scene.Add(before with { Hidden = false }), "it is back as it was at the start", 5),
            (() => scene.AddToFight([.. Enumerable.Range(1, 3).Select(i => before.At(before.Position + new Vector3(2 * i, 0, 0)) with { Name = "Goblin" })], 0),
                "three more of it stand in a row to the east, called Goblin 1 to 3, and are in the Initiative tab", 8),
            (() => Commands.StartFight(dm), "Goblin 1 has a marker over its name", 6),
            (() => dm.Session.Fight.Next(), "the marker is over Goblin 2", 5),
            (() => dm.Session.Fight.SetDefeated(Commands.Combatant(dm, "Goblin 3"), true), "Goblin 3 is gone, and is defeated in the Initiative tab", 6),
            (() => dm.Session.Fight.SetDefeated(Commands.Combatant(dm, "Goblin 3"), false), "Goblin 3 is back", 5),
            (() => dm.Session.Fight.End(), "the fight is over, the three still stand there, and no marker is left", 6),
            (dm.End, "everything is gone, and the session has ended", 1),
        ];
    }
}

static class SelfTest
{
    public static int Run(string relay)
    {
        var file = Path.GetTempFileName();
        var original = new Scene();
        original.Add(new SceneNpc(Guid.Empty, "Test Beak", new MonsterLook(431, 282, 156, 0.8f), new Place(73, 141, 0, null, null), 1, 2, 3, 0, 1, false));
        File.WriteAllText(file, "{\"Version\":1,\"Campaign\":{\"Scene\":" + SceneFile.Save(original).GetRawText() + "}}");
        using var dm = new Client(relay.Replace("127.0.0.1", "localhost"), "Stand-in DM");
        using var player = new Client(relay, "Test Player");
        var failed = 0;
        void Pump(double seconds) { for (var t = 0.0; t < seconds; t += 0.05) { dm.Tick(); player.Tick(); foreach (var r in dm.Session.Admissions.Pending.ToList()) dm.Session.Admit(r.PeerCode); Thread.Sleep(50); } }
        bool Until(Func<bool> met, double seconds = 10) { for (var t = 0.0; t < seconds && !met(); t += 0.05) Pump(0.05); return met(); }
        void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {what}"); if (!ok) failed++; }
        SceneNpc? Seen() => player.Session.CurrentSceneView.Npcs.SingleOrDefault();

        // Players know each NPC by an id of their own.
        SceneNpc? NoId(SceneNpc? seen) => seen is null ? null : seen with { Id = Guid.Empty };
        bool SameAsDm() => player.Session.CurrentSceneView.Npcs.Select(NoId).ToHashSet().SetEquals(dm.Session.Scene.Npcs.Select(NoId));

        dm.Session.StartHosting();
        Check("campaign file loads", Saved.Read(file) is { } scene && dm.Session.Scene.Restore(scene));
        File.Delete(file);
        Check("session starts", Until(() => dm.Session.Host.Phase == HostingPhase.Hosting));
        player.Session.RequestJoin(dm.Session.Host.Code!.Value);
        Check("player is let in", Until(() => player.Session.Join.Phase == JoinPhase.Admitted));
        Check("player gets the NPC in the same place", Until(() => Seen() is not null && SameAsDm()));
        Check("DM knows the player's plugin shows NPCs", dm.Session.Audience.SupportsNpcs(dm.Session.Audience.Recipients[0].PeerCode));
        foreach (var command in new[] { "move 1 east 2", "turn 1 90", "size 1 2", "rename 1 Old Grey", "add 1", "remove 2" })
        {
            Commands.Run(dm, command);
            Check(command, Until(SameAsDm));
        }

        Commands.Run(dm, "hide 1"); Check("hide", Until(() => Seen() is null));
        Commands.Run(dm, "move 1 west 1"); Pump(1); Check("moving it while hidden shows nothing", Seen() is null);
        Commands.Run(dm, "reveal 1"); Check("reveal", Until(() => Seen() is not null && SameAsDm()));
        Commands.Run(dm, "flood 1"); Check("flood ends on the final position", Until(() => Seen() is not null && SameAsDm()));
        Commands.Run(dm, "drop"); Pump(2); Check("NPC stays while the DM is cut off", Seen() is not null && dm.Session.InAHostedSession && !dm.Link.IsConnected);
        Commands.Run(dm, "size 1 3"); Commands.Run(dm, "restore");
        Check("change made while cut off arrives after restore", Until(() => Seen()?.Size == 3f, 40));
        var bodies = Enumerable.Range(0, 3).Select(_ => dm.Session.Scene.Npcs[0] with { Name = "Goblin" }).ToList();
        string[] Names() => [.. player.Session.CurrentSceneView.Npcs.Select(n => n.Name).Order()];
        Guid? Acting() => player.Session.CurrentSceneView.Npcs.SingleOrDefault(n => n.Combatant is { } c && c == player.Session.CurrentFightView.ActingId)?.Combatant;
        Check("bodies are added with the fight", dm.Session.Scene.AddToFight(bodies, 0) && Until(() => Names() is ["Goblin 1", "Goblin 2", "Goblin 3", _]));
        Commands.StartFight(dm); Check("player can tell whose turn it is", Until(() => Acting() == Commands.Combatant(dm, "Goblin 1")));
        dm.Session.Fight.SetDefeated(Commands.Combatant(dm, "Goblin 3"), true); Check("defeated body goes", Until(() => Names() is ["Goblin 1", "Goblin 2", _]));
        dm.Session.Fight.SetDefeated(Commands.Combatant(dm, "Goblin 3"), false); Check("undo brings it back", Until(() => Names().Length == 4));
        dm.Session.Fight.End(); Check("bodies stay after the fight, tied to nothing", Until(() => player.Session.CurrentSceneView.Npcs is { Count: 4 } left && left.All(n => n.Combatant is null)));
        Commands.Run(dm, "end"); Check("end removes everything", Until(() => player.Session.CurrentSceneView.Npcs.Count == 0));
        Console.WriteLine(failed == 0 ? "All passed." : $"{failed} failed.");
        return failed == 0 ? 0 : 1;
    }
}
