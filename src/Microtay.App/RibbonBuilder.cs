using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Fluent;
using Microtay.Editor;
using Microtay.Editor.Commands;
using Button = Fluent.Button;
using ComboBox = Fluent.ComboBox;
using MenuItem = Fluent.MenuItem;
using ToolTipService = System.Windows.Controls.ToolTipService;

namespace Microtay.App;

/// <summary>
/// Builds the Fluent ribbon from <see cref="RibbonLayout"/> and the <see cref="CommandRegistry"/>: every control comes
/// from a command, so there are no controls without behaviour. Commands that are not implemented yet are shown
/// disabled, with a tooltip saying so and when they are planned.
/// </summary>
sealed class RibbonBuilder(Func<EditorApp> app, CommandRegistry registry, Action<UiCommand, string?> run)
{
    /// <summary>Everything that must be refreshed when the session changes.</summary>
    readonly List<Action> refreshers = new();
    readonly List<(RibbonContextualTabGroup Group, List<(RibbonTabItem Tab, Func<EditorSession, bool> Visible)> Tabs)> contextual = new();

    public void Build(Ribbon ribbon)
    {
        var groups = new Dictionary<string, RibbonContextualTabGroup>();
        foreach (var def in RibbonLayout.Tabs)
        {
            var tab = new RibbonTabItem { Header = def.Label, KeyTip = def.KeyTip };
            foreach (var g in def.Groups) tab.Groups.Add(Group(g));
            if (def.ContextGroup is { } cg && def.Visible is { } visible)
            {
                if (!groups.TryGetValue(cg, out var group))
                {
                    group = new RibbonContextualTabGroup { Header = cg, Visibility = Visibility.Collapsed, Background = new SolidColorBrush(Color.FromRgb(0xE8, 0x9B, 0x3C)) };
                    groups[cg] = group;
                    ribbon.ContextualGroups.Add(group);
                    contextual.Add((group, new()));
                }
                tab.Group = group;
                contextual.First(c => c.Group == group).Tabs.Add((tab, visible));
            }
            ribbon.Tabs.Add(tab);
        }
    }

    RibbonGroupBox Group(RibbonGroup g)
    {
        var box = new RibbonGroupBox { Header = g.Label };
        foreach (var item in g.Items)
        {
            if (!registry.Contains(item.CommandId)) continue; // RibbonLayoutTests guarantee this never happens
            box.Items.Add(Control(registry[item.CommandId], item.Size));
        }
        return box;
    }

    public static RibbonControlSize Size(ItemSize s) => s switch
    {
        ItemSize.Large => RibbonControlSize.Large,
        ItemSize.Middle => RibbonControlSize.Middle,
        _ => RibbonControlSize.Small,
    };

    public static ScreenTip Tip(UiCommand c)
    {
        var lines = c.ScreenTip.Split('\n', 2);
        var tip = new ScreenTip { Title = lines[0], Text = lines.Length > 1 ? lines[1] : null, Width = 260 };
        if (!c.Implemented) tip.DisableReason = c.PlannedFor is null ? "עדיין לא מומש." : $"עדיין לא מומש (מתוכנן ל{c.PlannedFor}).";
        return tip;
    }

    /// <summary>Creates the control for a command. Also used for the quick access toolbar and the backstage.</summary>
    public FrameworkElement Control(UiCommand c, ItemSize size)
    {
        FrameworkElement el = c.Kind switch
        {
            ControlKind.ComboBox => Combo(c),
            ControlKind.ToggleButton => Toggle(c, size),
            ControlKind.CheckBox => Check(c),
            (ControlKind.Gallery or ControlKind.Menu) when c.Choices is not null => DropDown(c, size),
            _ => Plain(c, size),
        };
        el.ToolTip = Tip(c);
        ToolTipService.SetShowOnDisabled(el, true);
        if (c.KeyTip is not null) KeyTip.SetKeys(el, c.KeyTip);
        el.IsEnabled = c.IsEnabled(app());
        refreshers.Add(() => el.IsEnabled = c.IsEnabled(app()));
        return el;
    }

    Button Plain(UiCommand c, ItemSize size)
    {
        var b = new Button { Header = c.Label, Size = Size(size), Icon = IconSource.Get(c.Icon, 16), LargeIcon = IconSource.Get(c.Icon, 32) };
        b.Click += (_, _) => run(c, null);
        return b;
    }

    Fluent.ToggleButton Toggle(UiCommand c, ItemSize size)
    {
        var b = new Fluent.ToggleButton { Header = c.Label, Size = Size(size), Icon = IconSource.Get(c.Icon, 16), LargeIcon = IconSource.Get(c.Icon, 32) };
        b.Click += (_, _) => run(c, null);
        refreshers.Add(() => b.IsChecked = c.IsChecked?.Invoke(app()) ?? false);
        return b;
    }

    Fluent.CheckBox Check(UiCommand c)
    {
        var b = new Fluent.CheckBox { Header = c.Label };
        b.Click += (_, _) => run(c, null);
        refreshers.Add(() => b.IsChecked = c.IsChecked?.Invoke(app()) ?? false);
        return b;
    }

    DropDownButton DropDown(UiCommand c, ItemSize size)
    {
        var b = new DropDownButton { Header = c.Label, Size = Size(size), Icon = IconSource.Get(c.Icon, 16), LargeIcon = IconSource.Get(c.Icon, 32) };
        // Choices can depend on the document (colour scheme, fonts): rebuilt each time the menu opens.
        b.DropDownOpened += (_, _) =>
        {
            b.Items.Clear();
            using var colors = new Microtay.Rendering.PageRenderer(app().Session.Document);
            foreach (var choice in c.Choices!(app()))
            {
                var mi = new MenuItem { Header = choice.Label, Icon = ChoiceIcon(choice, colors) };
                mi.Click += (_, _) => run(c, choice.Arg);
                b.Items.Add(mi);
            }
        };
        b.Items.Add(new MenuItem { Header = "…", IsEnabled = false }); // placeholder so the arrow shows before the first opening
        return b;
    }

    static object? ChoiceIcon(UiChoice choice, Microtay.Rendering.PageRenderer colors)
    {
        if (choice.Icon is not null && Microtay.Rendering.Icons.Has(choice.Icon)) return new Image { Source = IconSource.Get(choice.Icon, 16), Width = 16, Height = 16 };
        // Colour choices get a swatch.
        if (Catalogs.TryParseColor(choice.Arg) is { } color)
        {
            var sk = colors.Color(color);
            return new Border
            {
                Width = 14, Height = 14, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromArgb(sk.Alpha, sk.Red, sk.Green, sk.Blue)),
            };
        }
        return null;
    }

    ComboBox Combo(UiCommand c)
    {
        var box = new ComboBox
        {
            Header = c.Id == "Font" || c.Id == "FontSize" ? null : c.Label, IsEditable = true, IsReadOnly = false,
            Width = c.Id switch { "Font" => 160, "FontSize" => 60, "ZoomClassic" => 150, _ => 160 },
        };
        bool updating = false;
        void Fill()
        {
            box.Items.Clear();
            foreach (var choice in c.Choices?.Invoke(app()) ?? [])
            {
                var item = new ComboBoxItem { Content = choice.Label, Tag = choice.Arg };
                if (c.Id == "Font") item.FontFamily = new FontFamily(choice.Label);
                box.Items.Add(item);
            }
        }
        Fill();
        box.DropDownOpened += (_, _) => { updating = true; Fill(); updating = false; };
        box.SelectionChanged += (_, _) =>
        {
            if (updating || box.SelectedItem is not ComboBoxItem item) return;
            run(c, item.Tag as string);
        };
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            run(c, box.Text);
            e.Handled = true;
            Keyboard.ClearFocus();
        };
        refreshers.Add(() =>
        {
            if (box.IsKeyboardFocusWithin) return;
            updating = true;
            box.SelectedItem = null;
            box.Text = c.CurrentValue?.Invoke(app()) ?? "";
            updating = false;
        });
        return box;
    }

    public void Refresh()
    {
        var a = app();
        foreach (var r in refreshers) r();
        foreach (var (group, tabs) in contextual)
        {
            bool any = false;
            foreach (var (tab, visible) in tabs)
            {
                bool v = visible(a.Session);
                tab.Visibility = v ? Visibility.Visible : Visibility.Collapsed;
                any |= v;
            }
            group.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
