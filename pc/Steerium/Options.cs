namespace Steerium;

public sealed class Options
{
    public string ConfigPath { get; private set; } = "config.json";
    public string? Host { get; private set; }
    public int? Port { get; private set; }
    public bool NoAdb { get; private set; }
    public bool NoPad { get; private set; }
    public bool Probe { get; private set; }
    public bool Raw { get; private set; }
    public bool Help { get; private set; }

    public static Options Parse(string[] args)
    {
        var options = new Options();

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--config": options.ConfigPath = Next(args, ref i); break;
                case "--host": options.Host = Next(args, ref i); break;
                case "--port": options.Port = int.Parse(Next(args, ref i)); break;
                case "--no-adb": options.NoAdb = true; break;
                case "--no-pad": options.NoPad = true; break;
                case "--probe": options.Probe = true; break;
                case "--raw": options.Raw = true; break;
                case "-h" or "--help" or "/?": options.Help = true; break;
                default:
                    Console.WriteLine($"Unknown option: {args[i]}");
                    options.Help = true;
                    break;
            }
        }

        return options;
    }

    private static string Next(string[] args, ref int i) =>
        ++i < args.Length ? args[i] : throw new ArgumentException($"missing value after {args[i - 1]}");
}
