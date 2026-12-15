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
var source = @"\\?\BTHENUM#{0000110a-0000-1000-8000-00805f9b34fb}#8&12345678&4&aabbccddeeff_C00000000#{6994ad04-93ef-11d0-a3cc-00a0c9223196}\SNK";
Check(PhoneAudio.Address(source) == first.Address, "receiver matches remote address case-insensitively");
Check(PhoneAudio.Address("Buds") == null && PhoneAudio.Address("Bluetooth#Bluetooth00:11:22:33:44:55") == null,
    "receiver does not guess from names or adapter IDs");
var autoPlayback = new AutoPlayback();
var ticks = 0;
Task Advance() { ticks++; return Task.CompletedTask; }
Check(await PhoneAudio.WaitForOpen(() => true, Advance) && ticks == 0, "no wait when Windows already opened");
Check(await PhoneAudio.WaitForOpen(() => ticks == 6, Advance) && ticks == 6, "keep receiver through delayed Opened state");
ticks = 0;
Check(!await PhoneAudio.WaitForOpen(() => false, Advance) && ticks == 80, "stop waiting on a failed negotiation");
var phone = first with { Connected = true, Headset = false };
var selected = new[] { first.Address };
Check(autoPlayback.Arrivals([], [phone]).Length == 0, "automatic playback opt-in");
Check(autoPlayback.Arrivals(selected, [first, second with { Connected = true }]).Length == 0, "skip offline and unselected sources");
Check(autoPlayback.Arrivals(selected, [phone with { Blocked = true }]).Length == 0, "skip blocked sources");
Check(autoPlayback.Arrivals(selected, [phone, phone]).SequenceEqual(selected), "start once for an already connected phone");
autoPlayback.Suppress(first.Address);
Check(autoPlayback.Arrivals(selected, [phone]).Length == 0, "manual stop survives repeated notifications");
autoPlayback.Arrivals(selected, [first]);
Check(autoPlayback.Arrivals(selected, [phone]).SequenceEqual(selected), "reconnect rearms playback");
autoPlayback.Forget(first.Address);
Check(autoPlayback.Arrivals(selected, [phone]).SequenceEqual(selected), "explicitly re-enable playback");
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
var background = new Rules
{
    Enabled = true,
    Profiles = [new("Discord.exe", new("C", "Calls"), new("M", "Mic"), true),
                new("Music.exe", new("B", "Speakers"), null, true)]
};
var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "discord.exe", "Music.exe" };
Check(!background.NeedsForeground() && background.NeedsRunning(), "running profiles skip foreground hooks");
Check(!disabled.NeedsRunning() && !empty.NeedsRunning() && !priorityOnly.NeedsRunning(), "no unnecessary running app queries");
Check(background.Choose("", false, ["B","C"], running)?.Id == "C", "running profile list order");
Check(background.Choose("", false, ["B"], running)?.Id == "B", "offline background fallback");
background.Profiles.Add(new("Game.exe", new("A", "Headphones"), null));
Check(background.Choose("game.exe", false, ["A","C"], running)?.Id == "A", "foreground beats background");
Check(background.Choose("game.exe", true, ["M"], running)?.Id == "M", "independent running mic");
Check(JsonSerializer.Deserialize<Profile>("""{"App":"legacy.exe","Output":null,"Input":null}""")?.Running == false,
    "legacy profiles use foreground");

var now = DateTimeOffset.UtcNow;
var timed = rules with { OverrideMinutes = 15 };
void Auto(int minutes, string app = "") => router.Apply(timed, app, endpoints,
    (input, role) => state[(input ? 3 : 0) + role],
    (id, role) => state[(id is "Z" or "M" ? 3 : 0) + role] = id, timestamp: now.AddMinutes(minutes));
Auto(0);
Auto(1);
Check(router.PauseText == "", "own changes do not pause");
state[0] = state[1] = state[2] = "B";
Auto(2, "Chat.exe");
Check(string.Concat(state) == "BBBMMM" && router.PauseText.Contains("Playback"), "manual output holds, input still switches");
Auto(16);
Check(state[1] == "B", "manual hold survives focus change");
Auto(17);
Check(state[1] == "A" && router.PauseText == "", "automatic resume at expiry");
state[1] = "B";
Auto(18);
router.Resume();
Auto(19);
Check(state[1] == "A", "resume now");
state[1] = "B";
Auto(20);
endpoints.RemoveAll(e => e.Id == "B");
Auto(21);
Check(state[1] == "A" && router.PauseText == "", "manual device removal resumes priority");
endpoints.RemoveAll(e => e.Id == "A");
state[1] = "X";
Auto(22,"Chat.exe");
Check(state[1] == "C" && router.PauseText == "", "automatic device fallback does not pause");

var battery = new BatteryPolicy();
var low = first with { Battery = 20, Connected = true };
Check(battery.Check([low], 0).Count == 0, "battery monitoring off");
Check(battery.Check([first, second with { Connected = true }], 20).Count == 0, "no invented battery values");
Check(battery.Check([low], 20).Count == 1 && battery.Check([low], 20).Count == 0, "alert once at threshold");
Check(battery.Check([low with { Battery = 45 }], 20).Count == 0 && battery.Check([low], 20).Count == 1,
    "rearm after charge");
var other = second with { Connected = true, Battery = 12 };
Check(BatteryPolicy.Indicator([low, other], null) == other && BatteryPolicy.Indicator([low, other], low.Address) == low,
    "tray prioritizes favorite then lowest reported charge");
var order = DeviceOrder.Move([first, second], [first.Address, "missing", second.Address], first.Address, 1);
Check(order.SequenceEqual(new[] { second.Address, "missing", first.Address }), "preserve absent device position");
Check(DeviceOrder.Sort([first, second], order).First() == second, "custom order overrides connection sort");

var memory = new VolumeMemory();
var speaker = new Endpoint("Speaker", "Speaker", false, true, null, null);
var mic = speaker with { Id = "Mic", Input = true };
var applied = new List<float>();
float Read(string id) => id == "Speaker" ? 0.37f : throw new Exception("unexpected input read");
void Write(string id, float level) => applied.Add(level);
memory.Update([speaker, mic], Read, Write);
memory.Update([speaker, mic], Read, Write);
Check(applied.Count == 0, "never change volume at launch or during continuous playback");
memory.Update([mic], Read, Write);
memory.Update([speaker, mic], Read, Write);
Check(applied.SequenceEqual(new[] { 0.37f }), "restore volume only on reconnect");
memory.Reset();
memory.Update([speaker], Read, Write);
Check(applied.Count == 1, "re-enabling memory learns current playback volume");
if (args.Contains("--live"))
{
    var live = Audio.Read(true);
    foreach (var ep in live.Where(e => !e.Input && e.Active))
        Check(Audio.ReadVolume(ep.Id) is >= 0 and <= 1, "read playback volume " + ep.Name);
    var devices = await Bluetooth.Read();
    var sources = await PhoneAudio.Discover();
    foreach (var device in devices.Where(d => sources.ContainsKey(d.Address)))
        Check(PhoneAudio.Address(sources[device.Address]) == device.Address, "phone audio interface " + device.Name);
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
