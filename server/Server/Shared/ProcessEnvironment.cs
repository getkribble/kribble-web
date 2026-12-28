using System.Diagnostics;

namespace Server.Shared;

public static class ProcessEnvironment
{
    /// <summary>Needed by Node and the generators.</summary>
    private static readonly HashSet<string> PassedVariables = new(StringComparer.OrdinalIgnoreCase)
    {
        "PATH", "TEMP", "TMP", "TMPDIR", "HOME", "USERPROFILE", "SYSTEMROOT", "SYSTEMDRIVE", "COMSPEC", "PATHEXT",
    };

    /// <summary>
    /// The environment can contain settings such as the database password, which must not
    /// reach a program that processes content of users.
    /// </summary>
    public static void RemoveSecrets(ProcessStartInfo startInfo)
    {
        foreach (var name in startInfo.Environment.Keys.ToList())
        {
            if (!PassedVariables.Contains(name))
            {
                startInfo.Environment.Remove(name);
            }
        }
    }
}
