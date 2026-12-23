using System.Text;

namespace Scaffss;

public static class SiteBuilder
{
    private const string IncludeStart = "{{{";
    private const string IncludeEnd = "}}}";

    /// <summary>Empties the output folder, then builds the input folder's site into it.</summary>
    /// <exception cref="BuildException">The site can't be built; the message says why.</exception>
    public static void Build(string inputFolder, string outputFolder, TextWriter log)
    {
        try
        {
            // Loaded before the output is emptied, so a bad config.json leaves the last build in place.
            var config = SiteConfig.Load(Path.Combine(inputFolder, "config.json"));
            EmptyFolder(outputFolder);
            BuildPages(
                Path.Combine(inputFolder, "scaffold"),
                Path.Combine(inputFolder, "components"),
                outputFolder,
                config,
                log);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new BuildException(exception.Message, exception);
        }

        log.WriteLine("Construction complete");
    }

    private static void EmptyFolder(string folder)
    {
        var directory = Directory.CreateDirectory(folder);
        foreach (var file in directory.GetFiles())
        {
            file.Delete();
        }

        foreach (var subdirectory in directory.GetDirectories())
        {
            subdirectory.Delete(recursive: true);
        }
    }

    private static void BuildPages(
        string scaffoldFolder, string componentsFolder, string outputFolder, SiteConfig config, TextWriter log)
    {
        var counter = 0;
        foreach (var folder in ScaffoldFolders(scaffoldFolder))
        {
            Directory.CreateDirectory(Path.Combine(outputFolder, Path.GetRelativePath(scaffoldFolder, folder)));

            foreach (var inputFile in Directory.GetFiles(folder).Order(StringComparer.Ordinal))
            {
                var relativePath = Path.GetRelativePath(scaffoldFolder, inputFile);
                var outputFile = Path.Combine(outputFolder, relativePath);
                log.WriteLine($"Constructing [{++counter}] {relativePath}");

                if (IsProcessed(inputFile))
                {
                    TextFile.Write(outputFile, BuildPage(inputFile, componentsFolder, config));
                }
                else
                {
                    CopyContents(inputFile, outputFile);
                }
            }
        }
    }

    /// <summary>
    /// The scaffold folder and everything below it, parents first. Symlinked folders aren't followed, and a missing
    /// scaffold folder builds an empty site, both as in the Python version.
    /// </summary>
    private static IEnumerable<string> ScaffoldFolders(string scaffoldFolder)
    {
        if (!Directory.Exists(scaffoldFolder))
        {
            return [];
        }

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = false,
        };
        return Directory.GetDirectories(scaffoldFolder, "*", options)
            .Order(StringComparer.Ordinal)
            .Prepend(scaffoldFolder);
    }

    private static bool IsProcessed(string file)
    {
        // A file called just ".html" or ".css" is a dotfile with no extension, so it's copied.
        var name = Path.GetFileName(file);
        return Path.GetExtension(name) is ".css" or ".html" && Path.GetFileNameWithoutExtension(name) != "";
    }

    private static string BuildPage(string page, string componentsFolder, SiteConfig config)
    {
        var output = new StringBuilder();
        foreach (var line in TextFile.ReadLines(page))
        {
            if (line.Contains(IncludeStart) && line.Contains(IncludeEnd))
            {
                AppendComponent(output, line, page, componentsFolder, config);
            }
            else
            {
                output.Append(config.InjectVariables(line, page));
            }
        }

        return output.ToString();
    }

    private static void AppendComponent(
        StringBuilder output, string hostLine, string page, string componentsFolder, SiteConfig config)
    {
        var component = hostLine.Replace(IncludeStart, "").Replace(IncludeEnd, "").Trim();
        var componentFile = Path.Combine(componentsFolder, component);
        if (!File.Exists(componentFile))
        {
            throw new BuildException($"Missing component '{component}' in {page}, expected it at {componentFile}");
        }

        // Counted in code points, so a character outside the BMP before the include indents by one space, not two.
        var indent = new string(' ', hostLine[..hostLine.IndexOf('{')].EnumerateRunes().Count());
        foreach (var componentLine in TextFile.ReadLines(componentFile))
        {
            output.Append(config.InjectVariables(indent + componentLine, componentFile));
        }
    }

    /// <summary>Copies only the bytes: File.Copy would carry over permissions, such as read-only, too.</summary>
    private static void CopyContents(string inputFile, string outputFile)
    {
        using var input = File.OpenRead(inputFile);
        using var output = File.Create(outputFile);
        input.CopyTo(output);
    }
}
