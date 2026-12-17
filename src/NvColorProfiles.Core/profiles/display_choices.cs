using nv_color_profiles.core.display;

namespace nv_color_profiles.core.profiles;

/// <summary>
/// One entry of the profile editor's display picker. <see cref="name"/> is the live label for a
/// connected display, the last known friendly name for a disconnected one, and null when the
/// display was never seen with a name (the UI then shows its id).
/// </summary>
public sealed record display_choice(string key, string? name, bool connected);

/// <summary>
/// Builds the profile editor's display picker. Displays that are switched off or unplugged keep
/// their per-display values in the profiles, so they stay in the picker (marked as disconnected)
/// instead of vanishing and leaving "All displays" as the only way to edit.
/// </summary>
public static class display_choices
{
    /// <summary>
    /// "All displays" first, then the connected displays in enumeration order, then every
    /// disconnected display that has its own values in a profile or is the remembered editor
    /// selection.
    /// </summary>
    public static IReadOnlyList<display_choice> build(IReadOnlyList<nv_display> connected, app_config config)
    {
        var choices = new List<display_choice> { new(profile.ALL_DISPLAYS, null, true) };
        var seen = new HashSet<string>(StringComparer.Ordinal) { profile.ALL_DISPLAYS };

        foreach (var d in connected)
        {
            var key = d.display_id.ToString();
            if (seen.Add(key))
            {
                choices.Add(new display_choice(key, d.label, true));
            }
        }

        var absent = config.profiles
            .SelectMany(p => p.displays.Keys)
            .Append(config.settings.editor_display)
            .Where(key => !string.IsNullOrEmpty(key) && seen.Add(key))
            .Select(key => new display_choice(key, config.display_names.GetValueOrDefault(key), false))
            .OrderBy(c => c.name ?? c.key, StringComparer.CurrentCultureIgnoreCase);
        choices.AddRange(absent);
        return choices;
    }

    /// <summary>Index of <paramref name="key"/> in <paramref name="choices"/>, or 0 (All displays).</summary>
    public static int index_of(IReadOnlyList<display_choice> choices, string? key)
    {
        for (var i = 0; i < choices.Count; i++)
        {
            if (string.Equals(choices[i].key, key, StringComparison.Ordinal))
            {
                return i;
            }
        }
        return 0;
    }
}
