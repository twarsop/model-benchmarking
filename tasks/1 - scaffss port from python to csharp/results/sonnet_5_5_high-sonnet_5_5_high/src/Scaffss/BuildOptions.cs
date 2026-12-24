namespace Scaffss;

/// <summary>The options a build (or watch) run is started with.</summary>
public sealed record BuildOptions(string InputFolder, string OutputFolder, bool Watch);
