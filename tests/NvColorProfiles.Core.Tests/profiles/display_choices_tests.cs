using nv_color_profiles.core.display;
using nv_color_profiles.core.profiles;

namespace nv_color_profiles.core.tests.profiles;

public sealed class display_choices_tests
{
    private const uint MONITOR = 0x1000;
    private const uint TV = 0x2000;

    private static readonly nv_display monitor = new(MONITOR, @"\\.\DISPLAY1", "Monitor");
    private static readonly nv_display tv = new(TV, @"\\.\DISPLAY2", "TV");

    private static app_config tv_only_config() => new()
    {
        settings = new app_settings { editor_display = TV.ToString() },
        profiles =
        {
            new profile
            {
                name = "Movie",
                displays =
                {
                    [profile.ALL_DISPLAYS] = color_settings.neutral,
                    [TV.ToString()] = new color_settings(60, 55, 1.1, 70, 0),
                },
            },
        },
        display_names = { [TV.ToString()] = "TV" },
    };

    [Fact]
    public void first_choice_is_all_displays()
    {
        var choices = display_choices.build(new[] { monitor, tv }, tv_only_config());

        Assert.Equal(profile.ALL_DISPLAYS, choices[0].key);
        Assert.Equal(new[] { profile.ALL_DISPLAYS, MONITOR.ToString(), TV.ToString() }, choices.Select(c => c.key));
        Assert.All(choices, c => Assert.True(c.connected));
    }

    [Fact]
    public void remembered_display_is_selected_when_connected()
    {
        var config = tv_only_config();
        var choices = display_choices.build(new[] { monitor, tv }, config);

        Assert.Equal(TV.ToString(), choices[display_choices.index_of(choices, config.settings.editor_display)].key);
    }

    [Fact]
    public void disconnected_display_with_own_values_stays_selectable()
    {
        var config = tv_only_config();
        var choices = display_choices.build(new[] { monitor }, config);

        var index = display_choices.index_of(choices, config.settings.editor_display);
        Assert.NotEqual(0, index);
        var entry = choices[index];
        Assert.Equal(TV.ToString(), entry.key);
        Assert.False(entry.connected);
        Assert.Equal("TV", entry.name);
    }

    [Fact]
    public void remembered_display_without_own_values_stays_selectable_while_disconnected()
    {
        var config = tv_only_config() with
        {
            profiles = new List<profile> { profile.uniform("Plain", color_settings.neutral) },
        };
        var choices = display_choices.build(new[] { monitor }, config);

        var entry = choices[display_choices.index_of(choices, TV.ToString())];
        Assert.Equal(TV.ToString(), entry.key);
        Assert.False(entry.connected);
    }

    [Fact]
    public void unknown_disconnected_display_has_no_name()
    {
        var config = tv_only_config() with { display_names = new() };
        var choices = display_choices.build(Array.Empty<nv_display>(), config);

        Assert.Null(choices.Single(c => c.key == TV.ToString()).name);
    }

    [Fact]
    public void index_of_unknown_key_falls_back_to_all_displays()
    {
        var choices = display_choices.build(new[] { monitor }, new app_config());
        Assert.Equal(0, display_choices.index_of(choices, "12345"));
    }

    [Fact]
    public void connected_display_uses_its_live_label()
    {
        var choices = display_choices.build(new[] { tv }, tv_only_config());
        Assert.Equal(tv.label, choices.Single(c => c.key == TV.ToString()).name);
    }

    [Fact]
    public void with_display_names_records_friendly_names_and_keeps_absent_ones()
    {
        var config = new app_config { display_names = { ["999"] = "Old TV" } };
        var unnamed = new nv_display(0x3000, @"\\.\DISPLAY3", "");

        var updated = config.with_display_names(new[] { monitor, unnamed });

        Assert.Equal("Monitor", updated.display_names[MONITOR.ToString()]);
        Assert.Equal("Old TV", updated.display_names["999"]);
        Assert.False(updated.display_names.ContainsKey(0x3000u.ToString()));
        Assert.False(config.display_names.ContainsKey(MONITOR.ToString())); // source left untouched
    }

    [Fact]
    public void key_in_several_profiles_is_listed_once()
    {
        var config = tv_only_config();
        config.profiles.Add(config.profiles[0] with { name = "Copy" });

        var choices = display_choices.build(new[] { monitor }, config);

        Assert.Single(choices, c => c.key == TV.ToString());
    }

    [Theory]
    [InlineData("{\"profiles\":[]}")]
    [InlineData("{\"display_names\":null,\"settings\":{\"editor_display\":null}}")]
    public void older_or_null_json_loads_with_defaults(string json)
    {
        var config = profile_store.from_json(json);

        Assert.NotNull(config);
        Assert.Empty(config.display_names);
        Assert.Equal(profile.ALL_DISPLAYS, config.settings.editor_display);
    }

    [Fact]
    public void sanitized_replaces_null_display_names_and_editor_display()
    {
        var config = new app_config
        {
            settings = new app_settings { editor_display = null! },
            display_names = null!,
        }.sanitized();

        Assert.NotNull(config.display_names);
        Assert.Equal(profile.ALL_DISPLAYS, config.settings.editor_display);
    }
}
