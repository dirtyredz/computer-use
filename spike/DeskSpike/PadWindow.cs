using System.Windows.Forms;

namespace DeskSpike;

/// <summary>
/// Harness-owned synthetic text target ("DeskSpike Pad"), run as its own process. Used instead of Windows 11
/// Notepad, which restores the owner's earlier tabs on launch and so cannot be a synthetic-only target.
/// </summary>
internal static class PadWindow
{
    public const string Title = "DeskSpike Pad";

    public const string StealerTitle = "DeskSpike Pad (focus stealer)";

    public static int Run(string title = Title)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        var box = new TextBox { Multiline = true, Dock = DockStyle.Fill, Font = new System.Drawing.Font("Consolas", 14), AccessibleName = "pad-text" };
        var form = new Form { Text = title, Width = title == Title ? 900 : 400, Height = title == Title ? 500 : 200, StartPosition = FormStartPosition.Manual, Left = title == Title ? 120 : 1100, Top = 120 };
        form.Controls.Add(box);
        Application.Run(form);
        return 0;
    }
}


