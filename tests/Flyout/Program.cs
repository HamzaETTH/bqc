using Bqc;
using System.Text.Json;

int passed = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException(name);
    Console.WriteLine("PASS " + name);
    passed++;
}

var first = new Device("AABBCCDDEEFF", "Buds", false, false, true, Guid.Empty, null, true);
var second = first with { Address = "112233445566" };
Check(Bluetooth.Resolve([first], "buds") == first, "case insensitive name");
Check(Bluetooth.Resolve([first, second], "aa-bb-cc-dd-ee-ff") == first, "exact address");
Check(Bluetooth.Resolve([first, second], "11:22:33:44:55:66") == second, "colon address");
try { Bluetooth.Resolve([first, second], "Buds"); throw new Exception("ambiguous"); }
catch (ArgumentException) { Check(true, "ambiguous names fail"); }
try { Bluetooth.Resolve([first], "Bud"); throw new Exception("partial"); }
catch (KeyNotFoundException) { Check(true, "partial name fails"); }

var rules = new Rules
{
    Enabled = true,
    Outputs = [new("A", "Headset"), new("B", "Speakers")],
    Profiles = [new("Chat.exe", new("C", "Calls"), new("M", "Microphone")),
                new("Game.exe", null, new("M", "Mic"))]
};
rules = JsonSerializer.Deserialize<Rules>(JsonSerializer.Serialize(rules))!;
var empty = new Rules { Enabled = true };
var priorityOnly = rules with { Profiles = [] };
var disabled = rules with { Enabled = false };
Check(!empty.NeedsForeground() && !empty.NeedsAudio(), "no work with empty rules");
Check(!disabled.NeedsForeground() && !disabled.NeedsAudio(), "no work while disabled");
Check(!priorityOnly.NeedsForeground() && priorityOnly.NeedsAudio(), "priority never watches processes");
Check(rules.NeedsForeground() && rules.NeedsAudio(), "enabled profiles request foreground events");
Check(rules.Choose("chat.EXE", false, ["A","B","C"])?.Id == "C", "foreground override after JSON roundtrip");
Check(rules.Choose("chat.exe", false, ["B"])?.Id == "B", "offline override uses available priority");
Check(rules.Choose("game.exe", false, ["A","B"])?.Id == "A", "independent priority for unspecified flow");
Check(rules.Choose("", true, ["M"]) == null, "unconfigured capture untouched");
var router = new Router();
var defaults = new[] { "X", "X", "Y", "Z", "Z", "Z" };
var state = defaults.ToArray();
var writes = 0;
List<Endpoint> endpoints = new[] { "X","Y","Z","A","B","C","M" }.Select(id =>
    new Endpoint(id, id, id is "Z" or "M", true, null, null)).ToList();

void Run(string app, bool enabled = true)
{
    router.Apply(rules with { Enabled = enabled }, app, endpoints,
        (input, role) => state[(input ? 3 : 0) + role],
        (id, role) => { writes++; state[(id is "Z" or "M" ? 3 : 0) + role] = id; });
}
Run("Chat.exe", false);
Check(writes == 0, "disabled is inert");
Run("");
Check(string.Concat(state) == "AAAZZZ", "highest playback across three roles");
Run("");
Check(writes == 3, "no repeated writes");
endpoints.RemoveAll(e => e.Id == "A");
Run("");
Check(string.Concat(state) == "BBBZZZ", "device removed");
Run("CHAT.EXE");
Check(string.Concat(state) == "CCCMMM", "two-direction override");
Run("");
Check(string.Concat(state) == "BBBZZZ", "profile exit restores mic and priority");
endpoints.Add(new("A","A",false,true,null,null));
Run("");
Check(string.Concat(state) == "AAAZZZ", "higher priority returned");
Run("", false);
Check(state.SequenceEqual(defaults), "per-role restore on disable");
if (args.Contains("--live"))
{
    var live = Audio.Read(true);
    var devices = await Bluetooth.Read();
    Check(devices.Count == devices.DistinctBy(d => d.Address).Count(), "unique device addresses");
    foreach (var flow in new[] { true, false })
        foreach (var role in Enumerable.Range(0, 3))
        {
            var id = Audio.Current(flow, role);
            Check(id == null || live.Any(e => e.Input == flow && e.Active && e.Id == id), "active default for flow " + flow + " role " + role);
        }
    foreach (var device in devices.Where(d => d.Headset))
        Check(live.Any(e => e.Container == device.Container && e.Filter != null), "audio filter for " + device.Name);
}
Console.WriteLine($"{passed} checks passed.");
