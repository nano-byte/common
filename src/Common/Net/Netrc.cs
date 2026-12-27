// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Net;
using NanoByte.Common.Storage;

namespace NanoByte.Common.Net;

/// <summary>
/// Represents data loaded from a .netrc file as a map from host names to credentials.
/// </summary>
public sealed class Netrc : Dictionary<string, NetworkCredential>
{
    /// <summary>
    /// The default path for the <c>.netrc</c> file. Usually in the home directory. Can be overriden via <c>NETRC</c> environment variable.
    /// </summary>
    public static string DefaultPath { get; } = Environment.GetEnvironmentVariable("NETRC") ?? Paths.Combine(Locations.HomeDir, ".netrc");

    /// <summary>
    /// Creates an empty map. Host names are case-insensitive.
    /// </summary>
    public Netrc() : base(StringComparer.OrdinalIgnoreCase) {}

    /// <summary>
    /// The credentials to use for hosts that are not listed (<c>default</c> entry); <c>null</c> if there are none.
    /// </summary>
    public NetworkCredential? Default { get; set; }

    /// <summary>
    /// Loads credentials from a .netrc file. Comments (<c>#</c>) and macros (<c>macdef</c>) are ignored.
    /// </summary>
    /// <param name="path">The path of the file to load.</param>
    /// <exception cref="IOException">A problem occurred while loading the file.</exception>
    /// <exception cref="UnauthorizedAccessException">Read access to the file was denied.</exception>
    public static Netrc Load(string path)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(path)) throw new ArgumentNullException(nameof(path));
        #endregion

        var result = new Netrc();

        bool isDefault = false;
        string? machine = null, login = null, password = null;

        void AddCredential()
        {
            if (login != null && password != null)
            {
                if (isDefault) result.Default ??= new NetworkCredential(login, password);
                else if (machine != null && !result.ContainsKey(machine)) result.Add(machine, new NetworkCredential(login, password));
            }

            isDefault = false;
            machine = login = password = null;
        }

        string? keyword = null;
        bool inMacro = false;
        foreach (string line in File.ReadAllLines(path))
        {
            if (inMacro)
            {
                inMacro = line.Length != 0; // Macros are terminated by an empty line
                continue;
            }

            foreach (string token in line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (keyword != null)
                {
                    // Ignore values of other keywords, such as "account"
                    if (keyword == "machine") machine = token;
                    else if (keyword == "login") login = token;
                    else if (keyword == "password") password = token;
                    keyword = null;
                    continue;
                }

                inMacro = token == "macdef";
                if (inMacro || token[0] == '#') break; // Ignore rest of line

                if (token is "machine" or "default") AddCredential();
                if (token == "default") isDefault = true;
                else keyword = token;
            }
        }

        AddCredential();

        return result;
    }

    /// <summary>
    /// Loads credentials from <see cref="DefaultPath"/>. Catches any exceptions and returns empty <see cref="Netrc"/> instead.
    /// </summary>
    public static Netrc LoadSafe()
    {
        try
        {
            return Load(DefaultPath);
        }
        catch (FileNotFoundException)
        {
            return new();
        }
        catch (Exception ex)
        {
            Log.Warn($"Failed to load .netrc file from {DefaultPath}", ex);
            return new();
        }
    }
}
