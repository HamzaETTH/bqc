using Bqc;
using System.Text.Json;

try
{
    switch (args)
    {
        case ["list"]:
            foreach (var d in await Bluetooth.Read())
                Console.WriteLine($"{d.Address}  {d.State,-14} {d.Name}");
            break;
        case ["list", "--json"]:
            Console.WriteLine(JsonSerializer.Serialize(await Bluetooth.Read()));
            break;
        case ["audio"]:
            Console.WriteLine(JsonSerializer.Serialize(Audio.Read(true)));
            break;
        case ["connect" or "disconnect" or "toggle" or "block" or "unblock", var selector]:
            Console.WriteLine(await Bluetooth.Execute(args[0], selector));
            break;
        default:
            Console.WriteLine("bqcctl list [--json] | audio | connect|disconnect|toggle|block|unblock <exact name or address>");
            Console.WriteLine("BQC contributors and HamzaETTH (2026). Redistribution permitted under GNU GPL v3. No warranty. See LICENSE.txt and NOTICE.txt.");
            return args is ["--help"] ? 0 : 1;
    }
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine(e.Message);
    return e switch { KeyNotFoundException => 2, ArgumentException => 3, _ => 4 };
}
