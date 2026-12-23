namespace Scaffss;

/// <summary>An expected build failure; the message is shown to the user.</summary>
public sealed class BuildException : Exception
{
    public BuildException(string message) : base(message)
    {
    }
}
