using BrowserChooser.Core.Models;

namespace BrowserChooser.Core.Profiles;

/// <summary>
/// Reads profile names from Firefox's profiles.ini. Each profile is a <c>[ProfileN]</c> section with
/// <c>Name=</c> and <c>Path=</c> keys. Each <c>[Install…]</c> section names, by path, the profile that one Firefox
/// installation opens by default. Other sections are ignored.
/// </summary>
internal static class FirefoxProfilesIniParser
{
    private const string LegacyDefaultProfileName = "default";

    public static IReadOnlyList<BrowserProfile> Parse(string content)
    {
        var profiles = new List<IniProfile>();
        var installDefaultPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (IniSection section in ReadSections(content))
        {
            if (section.Name.StartsWith("Profile", StringComparison.OrdinalIgnoreCase))
            {
                if (section.GetValue("Name") is { } name)
                    profiles.Add(new IniProfile(name, section.GetValue("Path")));
            }
            else if (section.Name.StartsWith("Install", StringComparison.OrdinalIgnoreCase) &&
                     section.GetValue("Default") is { } defaultPath)
            {
                installDefaultPaths.Add(defaultPath);
            }
        }

        // Only trust the [Install…] sections if they lead to a profile that is listed, so hiding the legacy
        // profile never leaves Firefox without one.
        bool hasInstallDefault = profiles.Any(IsInstallDefault);

        return profiles
            .Where(p => !(hasInstallDefault && IsUnusedLegacyDefault(p)))
            .DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p => new BrowserProfile(p.Name, p.Name))
            .ToList();

        bool IsInstallDefault(IniProfile profile) =>
            profile.Path is not null && installDefaultPaths.Contains(profile.Path);

        // Since version 67 Firefox creates "default-release" and opens that, but still adds an empty "default"
        // profile for older versions. Users never see it in Firefox, so don't offer it.
        bool IsUnusedLegacyDefault(IniProfile profile) =>
            profile.Name.Equals(LegacyDefaultProfileName, StringComparison.OrdinalIgnoreCase) && !IsInstallDefault(profile);
    }

    private static List<IniSection> ReadSections(string content)
    {
        var sections = new List<IniSection>();
        foreach (string rawLine in content.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line[0] is ';' or '#')
                continue;

            if (line[0] == '[' && line[^1] == ']')
            {
                sections.Add(new IniSection(line[1..^1].Trim()));
                continue;
            }

            int separator = line.IndexOf('=', StringComparison.Ordinal);
            if (separator > 0 && sections.Count > 0)
                sections[^1].Values[line[..separator].Trim()] = line[(separator + 1)..].Trim();
        }

        return sections;
    }

    private sealed record IniProfile(string Name, string? Path);

    private sealed record IniSection(string Name)
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

        public string? GetValue(string key) =>
            Values.TryGetValue(key, out string? value) && !string.IsNullOrWhiteSpace(value) ? value : null;
    }
}
