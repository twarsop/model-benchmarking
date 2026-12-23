namespace Scaffss;

public static class Cli
{
    private const int Success = 0;
    private const int BuildFailed = 1;
    private const int BadUsage = 2;

    private const string Usage = "usage: scaffss -i <input-folder> -o <output-folder> [--watch]";

    private const string Help = $"""
        {Usage}

        options:
          -h, --help                    Show this help message and exit.
          -i, --input-folder <folder>   The input folder scaffss will use to build the site.
          -o, --output-folder <folder>  The output folder the site is built to. Everything in it is deleted first.
          --watch                       Keep running, and rebuild whenever the input folder changes.
        """;

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Any(arg => arg is "-h" or "--help"))
        {
            stdout.WriteLine(Help);
            return Success;
        }

        if (!TryParse(args, out var options, out var error))
        {
            stderr.WriteLine(Usage);
            stderr.WriteLine($"scaffss: error: {error}");
            return BadUsage;
        }

        return options.Watch ? Watch(options, stdout, stderr) : Build(options, stdout, stderr);
    }

    private static int Build(BuildOptions options, TextWriter stdout, TextWriter stderr)
    {
        try
        {
            SiteBuilder.Build(options.InputFolder, options.OutputFolder, stdout);
            return Success;
        }
        catch (BuildException exception)
        {
            stderr.WriteLine(exception.Message);
            return BuildFailed;
        }
    }

    private static int Watch(BuildOptions options, TextWriter stdout, TextWriter stderr)
    {
        using var cancellation = new CancellationTokenSource();

        void OnCancelKeyPress(object? sender, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            cancellation.Cancel();
        }

        Console.CancelKeyPress += OnCancelKeyPress;
        try
        {
            return Watcher.Run(options, stdout, stderr, cancellation.Token);
        }
        finally
        {
            Console.CancelKeyPress -= OnCancelKeyPress;
        }
    }

    private static bool TryParse(string[] args, out BuildOptions options, out string error)
    {
        string? inputFolder = null;
        string? outputFolder = null;
        var watch = false;
        options = new BuildOptions("", "", false);
        error = "";

        for (var i = 0; i < args.Length; i++)
        {
            var name = args[i];
            string? value = null;

            // --option=value, which is also the way to pass a folder whose name starts with a dash
            var equals = name.IndexOf('=');
            if (name.StartsWith("--", StringComparison.Ordinal) && equals >= 0)
            {
                value = name[(equals + 1)..];
                name = name[..equals];
            }

            switch (name)
            {
                case "-i" or "--input-folder" or "-o" or "--output-folder":
                    if (value is null && i + 1 < args.Length && !args[i + 1].StartsWith('-'))
                    {
                        value = args[++i];
                    }

                    if (string.IsNullOrEmpty(value))
                    {
                        error = $"argument {name}: expected a folder";
                        return false;
                    }

                    if (name is "-i" or "--input-folder")
                    {
                        inputFolder = value;
                    }
                    else
                    {
                        outputFolder = value;
                    }

                    break;

                case "--watch" when value is null:
                    watch = true;
                    break;

                default:
                    error = $"unknown argument: {args[i]}";
                    return false;
            }
        }

        if (inputFolder is null)
        {
            error = "missing required argument: -i/--input-folder";
            return false;
        }

        if (outputFolder is null)
        {
            error = "missing required argument: -o/--output-folder";
            return false;
        }

        options = new BuildOptions(inputFolder, outputFolder, watch);
        return true;
    }
}
