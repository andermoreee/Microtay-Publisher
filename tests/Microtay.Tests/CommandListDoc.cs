using System.Text;
using Microtay.Editor.Commands;

namespace Microtay.Tests;

/// <summary>Keeps docs/ui_commands.md in step with the command registry and ribbon layout.</summary>
public class CommandListDoc
{
    public static string Generate()
    {
        var reg = StandardCommands.Create();
        var sb = new StringBuilder();
        sb.Append("# Ribbon commands: implemented and planned\n\n");
        sb.Append("Generated from `StandardCommands` and `RibbonLayout` by `CommandListDoc` (tests). Do not edit by hand.\n");
        sb.Append("A command marked *planned* is shown disabled in the ribbon, with a tooltip saying it is not implemented yet.\n\n");
        int impl = reg.All.Count(c => c.Implemented), total = reg.All.Count();
        sb.Append($"**{impl} of {total} commands implemented.**\n\n");
        var seen = new HashSet<string>();
        void Table(string title, IEnumerable<string> ids)
        {
            sb.Append($"## {title}\n\n| Id | Label | Status | Shortcut |\n|---|---|---|---|\n");
            foreach (var id in ids.Distinct())
            {
                var c = reg[id];
                seen.Add(id);
                var status = c.Implemented ? "implemented" : $"planned{(c.PlannedFor is null ? "" : $" ({c.PlannedFor})")}";
                sb.Append($"| `{c.Id}` | {c.Label} | {status} | {c.DisplayShortcut.Replace("|", "\\|")} |\n");
            }
            sb.Append('\n');
        }
        Table("File tab (backstage) and quick access", RibbonLayout.Backstage.Concat(RibbonLayout.QuickAccess));
        foreach (var tab in RibbonLayout.Tabs)
            Table(tab.ContextGroup is null ? tab.Label : $"{tab.ContextGroup} / {tab.Label}", tab.Groups.SelectMany(g => g.Items).Select(i => i.CommandId));
        var rest = reg.All.Where(c => !seen.Contains(c.Id)).Select(c => c.Id).Order(StringComparer.Ordinal).ToList();
        if (rest.Count > 0) Table("Other commands (shortcuts, menus)", rest);
        return sb.ToString().Replace("\r\n", "\n");
    }

    [Fact]
    public void DocMatchesRegistry()
    {
        var path = Path.Combine(TestPaths.RepoRoot, "docs", "ui_commands.md");
        var expected = Generate();
        if (Environment.GetEnvironmentVariable("MICROTAY_UPDATE_DOCS") == "1") File.WriteAllText(path, expected);
        Assert.True(File.Exists(path) && File.ReadAllText(path).Replace("\r\n", "\n") == expected,
            "docs/ui_commands.md is out of date: run the tests with MICROTAY_UPDATE_DOCS=1.");
    }
}
