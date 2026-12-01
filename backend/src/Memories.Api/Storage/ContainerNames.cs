using System.Text.RegularExpressions;

namespace Memories.Api.Storage;

/// <summary>
/// Every user gets their own container. Names follow Azure's rules: 3–63 characters, lower-case letters,
/// digits and single hyphens, starting and ending with a letter or digit.
/// </summary>
public static partial class ContainerNames
{
    /// <summary><c>u-</c> followed by the user's id as 32 lower-case hex digits: 34 characters.</summary>
    public static string ForUser(Guid userId) => "u-" + userId.ToString("N");

    public static bool IsValid(string name) => name.Length is >= 3 and <= 63 && AzureName().IsMatch(name);

    /// <summary>Where a photo's original file lives inside its owner's container. Chosen by the server, never by the phone.</summary>
    public static string OriginalBlob(Guid photoId) => "originals/" + photoId.ToString("N");

    [GeneratedRegex("^[a-z0-9](?!.*--)[a-z0-9-]*[a-z0-9]$")]
    private static partial Regex AzureName();
}
