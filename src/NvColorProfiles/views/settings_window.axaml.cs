using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using nv_color_profiles.app;
using nv_color_profiles.core.display;
using nv_color_profiles.core.profiles;
using nv_color_profiles.interop;
using nv_color_profiles.localization;

namespace nv_color_profiles.views;

// The window groups several independent editors (profiles, rules, schedules, hotkeys, import/export)
// behind one tabbed window. Each editor lives in its own settings_window.*.cs partial; this file
// holds the shared state, construction and the cross-cutting helpers they all use.
public partial class settings_window : Window
{
    private readonly app_host host;
    private IReadOnlyList<nv_display> displays;
    private app_config working;
    private IReadOnlyList<display_choice> monitor_choices = Array.Empty<display_choice>();
    private bool suppress_monitor_sync;
    private readonly ObservableCollection<profile_row> profile_rows = new();
    private readonly DispatcherTimer preview_timer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private readonly DispatcherTimer dirty_timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private string clean_snapshot = string.Empty;
    private string clean_title = string.Empty;
    private bool preview_dirty;
    private bool loading;
    private bool suppress_fallback_sync;
    private bool suppress_language_sync;
    private bool suppress_row_sync;

    // set when a language change asks the app to reopen this window so the new language takes hold
    internal bool reopen_for_language { get; private set; }
    internal int current_tab => tab_control.SelectedIndex;

    /// <summary>Raised after the Save button has persisted the current UI state, before the window closes.</summary>
    internal event Action? saved;

    /// <summary>Set by the host so the Settings window can trigger a manual "Check now" run. The
    /// callback returns the release URL when an update is available, or null otherwise.</summary>
    internal Func<Task<(string message, string? release_url)>>? manual_update_check;

    // parameterless ctor for the XAML designer / loader
    public settings_window()
    {
        host = null!;
        displays = Array.Empty<nv_display>();
        working = app_config.create_default();
        InitializeComponent();
    }

    internal settings_window(app_host host, int initial_tab = 0)
    {
        this.host = host;
        // enumerate once (re-querying per slider tick was the lag), but fresh: the cached list can
        // predate a display that came back after a layout switch
        host.invalidate_displays();
        displays = host.displays;
        working = clone(host.config).with_display_names(displays);
        InitializeComponent();

        profile_list.ItemsSource = profile_rows;

        save_button.Click += (_, _) => on_save();
        close_button.Click += (_, _) => Close();
        new_button.Click += async (_, _) => await on_new();
        duplicate_button.Click += (_, _) => on_duplicate();
        rename_button.Click += async (_, _) => await on_rename();
        delete_button.Click += async (_, _) => await on_delete();
        from_current_button.Click += (_, _) => on_from_current();
        reset_monitor_button.Click += (_, _) => on_reset_monitor();
        monitor_combo.SelectionChanged += (_, _) =>
        {
            // remember the pick so the editor reopens on it, also while that display is switched off
            if (!suppress_monitor_sync)
            {
                working = working with { settings = working.settings with { editor_display = selected_key() } };
            }
            load_editor();
        };
        profile_list.SelectionChanged += (_, _) => load_editor();
        // fold the fallback pick into working immediately, so it survives a profile add/rename/delete
        // (which rebuild the combo) instead of only being read at save time
        fallback_combo.SelectionChanged += (_, _) =>
        {
            if (!suppress_fallback_sync && fallback_combo.SelectedItem is string name)
            {
                working = working with { settings = working.settings with { fallback_profile = name } };
            }
        };

        rule_new.Click += async (_, _) => await on_rule_new();
        rule_edit.Click += async (_, _) => await on_rule_edit();
        rule_delete.Click += (_, _) => on_rule_delete();
        rule_up.Click += (_, _) => move_rule(-1);
        rule_down.Click += (_, _) => move_rule(1);

        schedule_new.Click += async (_, _) => await on_schedule_new();
        schedule_edit.Click += async (_, _) => await on_schedule_edit();
        schedule_delete.Click += (_, _) => on_schedule_delete();
        delay_slider.ValueChanged += (_, _) => update_delay_label();
        export_button.Click += async (_, _) => await on_export();
        import_button.Click += async (_, _) => await on_import();
        diagnostic_bundle_button.Click += async (_, _) => await on_export_diagnostic_bundle();
        licenses_button.Click += async (_, _) => await licenses_window.show(this);
        check_updates_button.Click += async (_, _) => await on_check_updates_now();
        open_release_button.Click += (_, _) => on_open_release_url();

        profile_hotkey_change.Click += async (_, _) => await on_profile_hotkey_change();
        profile_hotkey_clear.Click += (_, _) => on_profile_hotkey_clear();

        hk_next_change.Click += async (_, _) => await rebind(hotkey_service.hotkey_kind.profile_next);
        hk_prev_change.Click += async (_, _) => await rebind(hotkey_service.hotkey_kind.profile_prev);
        hk_toggle_change.Click += async (_, _) => await rebind(hotkey_service.hotkey_kind.toggle_auto);
        hk_next_reset.Click += (_, _) => reset_binding(hotkey_service.hotkey_kind.profile_next);
        hk_prev_reset.Click += (_, _) => reset_binding(hotkey_service.hotkey_kind.profile_prev);
        hk_toggle_reset.Click += (_, _) => reset_binding(hotkey_service.hotkey_kind.toggle_auto);

        language_combo.Items.Add(i18n.t("language.auto"));
        language_combo.Items.Add("Deutsch");
        language_combo.Items.Add("English");
        language_combo.SelectionChanged += (_, _) => on_language_changed();
        delay_value.PointerPressed += on_delay_direct_input;
        // Ctrl+Click on the slider opens direct entry instead of jumping the thumb (tunnel, pre-empts the slider)
        delay_slider.AddHandler(InputElement.PointerPressedEvent, on_delay_slider_pressed, RoutingStrategies.Tunnel, handledEventsToo: true);

        foreach (var s in new[] { brightness_slider, contrast_slider, gamma_slider, vibrance_slider, hue_slider })
        {
            s.ValueChanged += (_, _) => on_slider_changed();
        }
        // Ctrl+Click on the value (or slider) for exact entry; gamma's slider holds the value *100
        wire_direct_entry(brightness_value, brightness_slider, 1);
        wire_direct_entry(contrast_value, contrast_slider, 1);
        wire_direct_entry(gamma_value, gamma_slider, 100);
        wire_direct_entry(vibrance_value, vibrance_slider, 1);
        wire_direct_entry(hue_value, hue_slider, 1);
        preview_timer.Tick += do_preview;
        Closed += (_, _) => { preview_timer.Stop(); dirty_timer.Stop(); };
        // persist edits when the window closes, so nothing is lost by closing without "Save"
        Closing += (_, _) => persist();
        // hint the close button that closing still commits any unsaved edits
        ToolTip.SetTip(close_button, i18n.t("close.saves_hint"));

        populate_profiles();
        populate_monitors();
        populate_fallback();
        load_general();
        working.rules.Sort((a, b) => a.priority.CompareTo(b.priority));
        refresh_rules();
        refresh_schedules();
        location_label.Text = string.Format(i18n.t("config_location"), nv_color_profiles.core.app_paths.config_file);

        // dirty-tracking: snapshot the config, then poll for divergence and reflect it in the title
        // and save-button state
        clean_title = Title ?? string.Empty;
        clean_snapshot = dirty_snapshot();
        dirty_timer.Tick += (_, _) => refresh_dirty_state();
        dirty_timer.Start();
        refresh_dirty_state();

        if (profile_list.ItemCount > 0)
        {
            profile_list.SelectedIndex = 0;
        }
        tab_control.SelectedIndex = initial_tab; // restore the tab after a language-change reopen
    }

    private void populate_profiles()
    {
        var index = profile_list.SelectedIndex;
        suppress_row_sync = true;
        // detach change handlers so cleared rows don't fire back into working
        foreach (var old in profile_rows)
        {
            old.PropertyChanged -= on_profile_row_changed;
        }
        profile_rows.Clear();
        var tooltip = i18n.t("profile.include_in_cycle_hint");
        foreach (var p in working.profiles)
        {
            var row = new profile_row(p.name, p.include_in_cycle, tooltip, hotkey_suffix_for(p));
            row.PropertyChanged += on_profile_row_changed;
            profile_rows.Add(row);
        }
        refresh_row_toggle_state();
        suppress_row_sync = false;
        if (index >= 0 && index < profile_list.ItemCount)
        {
            profile_list.SelectedIndex = index;
        }
    }

    // formatted "[Strg+Alt+D]" suffix for the profile-list row; empty when no direct hotkey is set
    private static string hotkey_suffix_for(profile p)
        => p.hotkey is { is_set: true } ? "[" + p.hotkey.display_name(i18n.is_english) + "]" : string.Empty;

    // updates the suffix on every existing row in-place — used when a global-hotkey change may have
    // altered the label of a per-profile hotkey (it hasn't changed for the profile row itself, but
    // callers here also re-run when profile hotkeys are edited so the suffix always stays fresh).
    private void refresh_profile_row_labels_impl()
    {
        for (var i = 0; i < profile_rows.Count && i < working.profiles.Count; i++)
        {
            profile_rows[i].hotkey_suffix = hotkey_suffix_for(working.profiles[i]);
        }
    }

    private void on_profile_row_changed(object? sender, PropertyChangedEventArgs e)
    {
        if (suppress_row_sync || sender is not profile_row row)
        {
            return;
        }
        if (e.PropertyName != nameof(profile_row.is_in_cycle))
        {
            return;
        }
        var idx = profile_rows.IndexOf(row);
        if (idx < 0 || idx >= working.profiles.Count)
        {
            return;
        }
        working.profiles[idx] = working.profiles[idx] with { include_in_cycle = row.is_in_cycle };
        refresh_row_toggle_state();
    }

    // UX guard: when exactly one profile is still included, disable that row's checkbox so the
    // user cannot end up with an empty pool that makes the hotkeys silently no-op
    private void refresh_row_toggle_state()
    {
        var included = profile_rows.Count(r => r.is_in_cycle);
        foreach (var r in profile_rows)
        {
            r.can_toggle = !(included == 1 && r.is_in_cycle);
        }
    }

    private void populate_monitors()
    {
        // rebuilding clears the selection; keep that transient state out of the remembered pick
        suppress_monitor_sync = true;
        monitor_choices = display_choices.build(displays, working);
        monitor_combo.Items.Clear();
        foreach (var c in monitor_choices)
        {
            monitor_combo.Items.Add(choice_label(c));
        }
        monitor_combo.SelectedIndex = display_choices.index_of(monitor_choices, working.settings.editor_display);
        suppress_monitor_sync = false;
    }

    /// <summary>
    /// Re-reads the connected displays after a display change, so a display switched off or back
    /// on while the window is open shows its current state. The picked display stays selected.
    /// </summary>
    internal void refresh_displays()
    {
        displays = host.displays;
        working = working.with_display_names(displays);
        populate_monitors();
    }

    private static string choice_label(display_choice c)
    {
        if (c.key == profile.ALL_DISPLAYS)
        {
            return i18n.t("all_displays");
        }
        if (c.connected && c.name is not null)
        {
            return c.name;
        }
        var name = c.name ?? (uint.TryParse(c.key, out var id)
            ? string.Format(i18n.t("monitor.unnamed"), $"0x{id:X8}")
            : c.key);
        return string.Format(i18n.t("monitor.disconnected_label"), name);
    }

    private void populate_fallback()
    {
        // rebuilding clears the selection (and would fire SelectionChanged with junk) — suppress the
        // sync so the user's saved-in-working choice drives the re-selection, not the transient state
        suppress_fallback_sync = true;
        var current = working.settings.fallback_profile;
        fallback_combo.Items.Clear();
        foreach (var p in working.profiles)
        {
            fallback_combo.Items.Add(p.name);
        }
        var idx = working.profiles.FindIndex(p => string.Equals(p.name, current, StringComparison.OrdinalIgnoreCase));
        fallback_combo.SelectedIndex = idx >= 0 ? idx : (fallback_combo.ItemCount > 0 ? 0 : -1);
        suppress_fallback_sync = false;
    }

    private void load_general()
    {
        autostart_check.IsChecked = host.autostart_enabled;
        restore_check.IsChecked = working.settings.restore_on_exit;
        diagnostic_check.IsChecked = working.settings.diagnostic_logging;
        hotkeys_check.IsChecked = working.settings.hotkeys_enabled;
        update_check_check.IsChecked = working.settings.update_check_enabled;
        refresh_hotkey_labels();
        delay_slider.Value = Math.Clamp(working.settings.switch_delay_ms, 0, 60000);
        update_delay_label();

        suppress_language_sync = true;
        language_combo.SelectedIndex = working.settings.language switch { "de" => 1, "en" => 2, _ => 0 };
        suppress_language_sync = false;
    }

    private string? pending_release_url;

    private async Task on_check_updates_now()
    {
        if (manual_update_check is null)
        {
            return;
        }
        check_updates_button.IsEnabled = false;
        open_release_button.IsVisible = false;
        pending_release_url = null;
        update_status.Text = i18n.t("updates.checking");
        try
        {
            var (message, release_url) = await manual_update_check.Invoke();
            update_status.Text = message;
            pending_release_url = release_url;
            open_release_button.IsVisible = release_url is not null;
        }
        finally
        {
            check_updates_button.IsEnabled = true;
        }
    }

    private void on_open_release_url()
    {
        if (string.IsNullOrWhiteSpace(pending_release_url))
        {
            return;
        }
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(pending_release_url) { UseShellExecute = true });
        }
        catch
        {
            // best-effort — a broken URL should not crash the settings window
        }
    }

    private void on_language_changed()
    {
        if (suppress_language_sync)
        {
            return;
        }
        var code = language_combo.SelectedIndex switch { 1 => "de", 2 => "en", _ => "auto" };
        if (string.Equals(code, working.settings.language, StringComparison.Ordinal))
        {
            return;
        }
        working = working with { settings = working.settings with { language = code } };
        i18n.set_language(i18n.resolve(code));
        // the XAML labels are resolved at load, so reopen the window to apply the new language now
        reopen_for_language = true;
        Close();
    }

    private void update_delay_label() => delay_value.Text = $"{delay_slider.Value / 1000.0:0.0} s";

    private profile? selected_profile()
        => profile_list.SelectedIndex is var i && i >= 0 && i < working.profiles.Count ? working.profiles[i] : null;

    private string selected_key()
    {
        var i = monitor_combo.SelectedIndex;
        return i >= 0 && i < monitor_choices.Count ? monitor_choices[i].key : profile.ALL_DISPLAYS;
    }

    private bool selected_is_connected()
    {
        var i = monitor_combo.SelectedIndex;
        return i < 0 || i >= monitor_choices.Count || monitor_choices[i].connected;
    }

    private List<string> profile_names() => working.profiles.Select(p => p.name).ToList();

    private static int clamp(int value, int min, int max) => Math.Clamp(value, min, max);

    private static app_config clone(app_config c) => c with
    {
        settings = c.settings with { },
        profiles = c.profiles
            .Select(p => p with { displays = new Dictionary<string, color_settings>(p.displays) })
            .ToList(),
        rules = c.rules.ToList(),
        schedules = c.schedules.ToList(),
    };
}

/// <summary>Row view-model bound to the profile ListBox: name label, the include-in-cycle checkbox
/// and an optional grey suffix that shows the profile's direct hotkey. Two-way bindings mutate
/// <see cref="is_in_cycle"/>; the containing window listens for the property change and pushes the
/// value back into its working config.</summary>
internal sealed class profile_row : INotifyPropertyChanged
{
    public profile_row(string name, bool is_in_cycle, string tooltip, string hotkey_suffix)
    {
        this.name = name;
        _is_in_cycle = is_in_cycle;
        _can_toggle = true;
        this.tooltip = tooltip;
        _hotkey_suffix = hotkey_suffix;
    }

    public string name { get; }
    public string tooltip { get; }

    private bool _is_in_cycle;
    public bool is_in_cycle
    {
        get => _is_in_cycle;
        set
        {
            if (_is_in_cycle == value)
            {
                return;
            }
            _is_in_cycle = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(is_in_cycle)));
        }
    }

    private bool _can_toggle;
    public bool can_toggle
    {
        get => _can_toggle;
        set
        {
            if (_can_toggle == value)
            {
                return;
            }
            _can_toggle = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(can_toggle)));
        }
    }

    private string _hotkey_suffix;
    public string hotkey_suffix
    {
        get => _hotkey_suffix;
        set
        {
            if (string.Equals(_hotkey_suffix, value, StringComparison.Ordinal))
            {
                return;
            }
            _hotkey_suffix = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(hotkey_suffix)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(has_hotkey)));
        }
    }

    public bool has_hotkey => _hotkey_suffix.Length > 0;

    public event PropertyChangedEventHandler? PropertyChanged;
}
