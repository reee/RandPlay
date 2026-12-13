namespace RandPlay.App.Startup;

/// <summary>解析后的命令行（功能规格 §5.9）。命令行输出固定为英文（FR-9.7）。</summary>
public sealed record CommandLineOptions
{
    public const string Usage =
        "Usage: randplay [options]\n"
        + "\n"
        + "Options:\n"
        + "  --data-dir <path>        Store settings and the index in this directory\n"
        + "  --open-random            Open a random file (forwarded to the running instance)\n"
        + "  --version                Print the version and exit\n"
        + "  --help, -h, -?           Show this help and exit\n";

    public string? DataDirectory { get; init; }

    public bool OpenRandom { get; init; }

    public bool ShowVersion { get; init; }

    public bool ShowHelp { get; init; }

    /// <summary>参数不合法时的说明；为 <c>null</c> 表示解析成功。</summary>
    public string? Error { get; init; }

    /// <param name="args">命令行参数。</param>
    public static CommandLineOptions Parse(string[] args)
    {
        string? dataDirectory = null;
        bool openRandom = false;
        bool showVersion = false;
        bool showHelp = false;

        for (int index = 0; index < args.Length; index++)
        {
            string argument = args[index];
            (string name, string? inlineValue) = SplitName(argument);

            if (name == "--data-dir")
            {
                if (!TryTakeValue(args, ref index, inlineValue, out string? dataDirectoryValue)
                    || string.IsNullOrWhiteSpace(dataDirectoryValue))
                {
                    return Fail("missing value for --data-dir");
                }

                dataDirectory = dataDirectoryValue;
            }
            else if (name == "--open-random")
            {
                openRandom = true;
            }
            else if (name == "--version")
            {
                showVersion = true;
            }
            else if (name is "--help" or "-h" or "-?")
            {
                showHelp = true;
            }
            else
            {
                return Fail($"unknown argument '{argument}'");
            }
        }

        return new CommandLineOptions
        {
            DataDirectory = dataDirectory,
            OpenRandom = openRandom,
            ShowVersion = showVersion,
            ShowHelp = showHelp,
        };
    }

    private static (string Name, string? InlineValue) SplitName(string argument)
    {
        int separator = argument.IndexOf('=');
        if (argument.StartsWith("--", StringComparison.Ordinal) && separator > 2)
        {
            return (argument[..separator], argument[(separator + 1)..]);
        }

        return (argument, null);
    }

    /// <summary>取走参数值：优先用 <c>--name=value</c> 的内联值，否则消费下一个参数。</summary>
    private static bool TryTakeValue(string[] args, ref int index, string? inlineValue, out string? value)
    {
        if (inlineValue is not null)
        {
            value = inlineValue;
            return true;
        }

        if (index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            index++;
            value = args[index];
            return true;
        }

        value = null;
        return false;
    }

    private static CommandLineOptions Fail(string message) => new() { Error = message };
}
