using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using Stello.FlipSight.LocalServer;

if (args.Contains("--help"))
{
    Console.WriteLine("""
        A small FlipSight on this computer, to try Stello without the real site.

          Stello.FlipSight.LocalServer [port=5210] [clock=60] [delay=0.5] [travel=0.1-1.5] [auto=on] [certificate=file.pfx]

          port         where it listens (this computer only)
          clock        seconds for each side of a game
          delay        seconds the server's own bots think about a move
          travel       seconds a bot's move is on its way while its clock runs: one number, or two for uneven times
          auto         on: offers a match to every bot that is online, like the site's automatic matching
          certificate  use https; the site's own connector (bot_match_client.py) needs it

        In Stello GGS, set the server on the page My bot to the address shown and the token to fsbm_ and a name, e.g. fsbm_stello.
        """);
    return 0;
}

Dictionary<string, string> given = args.Select(a => a.Split('=', 2)).ToDictionary(a => a[0], a => a.ElementAtOrDefault(1) ?? "");
double Number(string name, double usual) => given.TryGetValue(name, out string? text) ? double.Parse(text, CultureInfo.InvariantCulture) : usual;

double[] travel = [.. given.GetValueOrDefault("travel", "0").Split('-').Select(t => double.Parse(t, CultureInfo.InvariantCulture))];

await using FlipSightLocalServer server = await FlipSightLocalServer.StartAsync(new LocalServerOptions
{
    Port = (int)Number("port", 5210),
    ClockSeconds = Number("clock", 60),
    Delay = TimeSpan.FromSeconds(Number("delay", 0.5)),
    Travel = (TimeSpan.FromSeconds(travel[0]), TimeSpan.FromSeconds(travel[^1])),
    AutomaticMatches = given.GetValueOrDefault("auto") == "on",
    Certificate = given.TryGetValue("certificate", out string? file) ? X509CertificateLoader.LoadPkcs12FromFile(file, null) : null,
    Seed = Environment.TickCount,
    Log = text => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {text}"),
});
Console.WriteLine($"FlipSight on this computer: {server.Address}  (Ctrl+C stops it)");
var stopped = new TaskCompletionSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stopped.TrySetResult();
};
// The web server inside takes this signal for itself, which would leave the program running without it.
using IDisposable terminated = PosixSignalRegistration.Create(PosixSignal.SIGTERM, _ => stopped.TrySetResult());
await stopped.Task;
return 0;
