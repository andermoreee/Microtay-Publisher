using System.IO;
using System.Windows;
using System.Windows.Shell;

namespace Microtay.App;

/// <summary>
/// The taskbar jump list (right-click on the taskbar button): recent publications and "new publication".
/// Each entry starts this .exe with the file as its argument, so it works whether or not the user chose to
/// associate .mtp or .pub with Microtay (Windows' own Recent category needs an association).
/// </summary>
static class TaskbarJumpList
{
    public static void Update(IReadOnlyList<string> recent)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe is null) return;
            var list = new JumpList { ShowRecentCategory = false, ShowFrequentCategory = false };
            list.JumpItems.Add(new JumpTask
            {
                Title = "פרסום חדש",
                Description = "פתיחת חלון עם פרסום ריק",
                ApplicationPath = exe,
                IconResourcePath = exe,
            });
            foreach (var path in recent.Take(10))
                list.JumpItems.Add(new JumpTask
                {
                    CustomCategory = "אחרונים",
                    Title = Path.GetFileName(path),
                    Description = path,
                    ApplicationPath = exe,
                    Arguments = $"\"{path}\"",
                    IconResourcePath = exe,
                });
            JumpList.SetJumpList(Application.Current, list);
            list.Apply();
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            // The jump list is a convenience: if the shell refuses it, the recent list in the File tab still works.
        }
    }
}
