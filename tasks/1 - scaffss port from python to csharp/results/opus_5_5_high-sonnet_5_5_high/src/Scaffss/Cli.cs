namespace Scaffss;

public static class Cli
{
    private const string Usage = "usage: scaffss [-h] -i INPUT_FOLDER -o OUTPUT_FOLDER [--watch]";

    private const string Help = Usage + @"

Super Cool Awesome Framework For Static Sites.

options:
  -h, --help                           show this help message and exit
  -i, --input-folder INPUT_FOLDER      The location of the input folder scaffss will use to build the site.
  -o, --output-folder OUTPUT_FOLDER    The location of the output folder scaffss will use to output the built site to.
  --watch                              Rebuild whenever the input folder changes, until interrupted.";

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        string? input = null;
        string? output = null;
        var watch = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "-h":
                case "--help":
                    stdout.WriteLine(Help);
                    return 0;
                case "--watch":
                    watch = true;
                    break;
                case "-i":
                case "--input-folder":
                    if (i + 1 >= args.Length)
                    {
                        return UsageError(stderr, $"argument {arg}: expected one argument");
                    }
                    input = args[++i];
                    break;
                case "-o":
                case "--output-folder":
                    if (i + 1 >= args.Length)
                    {
                        return UsageError(stderr, $"argument {arg}: expected one argument");
                    }
                    output = args[++i];
                    break;
                default:
                    return UsageError(stderr, $"unrecognized argument: {arg}");
            }
        }

        if (input is null)
        {
            return UsageError(stderr, "the following argument is required: -i/--input-folder");
        }
        if (output is null)
        {
            return UsageError(stderr, "the following argument is required: -o/--output-folder");
        }

        var options = new BuildOptions(input, output, watch);

        if (options.Watch)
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
        stderr.WriteLine(Usage);
        stderr.WriteLine($"scaffss: error: {message}");
        return 2;
    }
}
