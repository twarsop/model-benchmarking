namespace Scaffss;

/// <summary>Command line handling: parses the arguments and runs a build or watch.</summary>
public static class Cli
{
    private const string UsageLine = "usage: scaffss -i INPUT_FOLDER -o OUTPUT_FOLDER [--watch] [-h]";

    private const string HelpText = UsageLine + @"

Super Cool Awesome Framework For Static Sites.

options:
  -i, --input-folder INPUT_FOLDER
                        The location of the input folder scaffss will use to build the site.
  -o, --output-folder OUTPUT_FOLDER
                        The location of the output folder scaffss will use to output the built site to.
                        Everything under it is deleted before each build.
  --watch               Build once, then keep watching the input folder and rebuild when it changes.
                        Press Ctrl+C to stop.
  -h, --help            Show this help message and exit.";

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        string? input = null;
        string? output = null;
        var watch = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            string? inlineValue = null;
            var option = arg;

            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                var equals = arg.IndexOf('=');
                if (equals > 0)
                {
                    option = arg[..equals];
                    inlineValue = arg[(equals + 1)..];
                }
            }
            else if (arg.Length > 2 && arg[0] == '-' && (arg[1] == 'i' || arg[1] == 'o'))
            {
                option = arg[..2];
                inlineValue = arg[2..];
            }

            switch (option)
            {
                case "-h":
                case "--help":
                    stdout.WriteLine(HelpText);
                    return 0;
                case "--watch":
                    if (inlineValue != null)
                    {
                        return UsageError(stderr, "argument --watch: ignored explicit argument '" + inlineValue + "'");
                    }

                    watch = true;
                    break;
                case "-i":
                case "--input-folder":
                case "-o":
                case "--output-folder":
                    var value = inlineValue;
                    if (value == null)
                    {
                        if (i + 1 >= args.Length || (args[i + 1].StartsWith('-') && args[i + 1].Length > 1))
                        {
                            return UsageError(stderr, "argument " + option + ": expected one argument");
                        }

                        value = args[++i];
                    }

                    if (option is "-i" or "--input-folder")
                    {
                        input = value;
                    }
                    else
                    {
                        output = value;
                    }

                    break;
                default:
                    return UsageError(stderr, "unrecognized arguments: " + arg);
            }
        }

        if (string.IsNullOrEmpty(input))
        {
            return UsageError(stderr, "the following arguments are required: -i/--input-folder");
        }

        if (string.IsNullOrEmpty(output))
        {
            return UsageError(stderr, "the following arguments are required: -o/--output-folder");
        }

        var options = new BuildOptions(input, output, watch);

        if (watch)
        {
            using var cts = new CancellationTokenSource();
            ConsoleCancelEventHandler handler = (_, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
            };

            Console.CancelKeyPress += handler;
            try
            {
                return Watcher.Run(options, stdout, stderr, cts.Token);
            }
            finally
            {
                Console.CancelKeyPress -= handler;
            }
        }

        try
        {
            SiteBuilder.Build(options.InputFolder, options.OutputFolder, stdout);
            return 0;
        }
        catch (BuildException ex)
        {
            stderr.WriteLine(ex.Message);
            return 1;
        }
    }

    private static int UsageError(TextWriter stderr, string message)
    {
        stderr.WriteLine(UsageLine);
        stderr.WriteLine("scaffss: error: " + message);
        return 2;
    }
}
