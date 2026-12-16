using System.Windows.Forms;

namespace DeskSpike;

/// <summary>The harness's own topmost window, used to occlude the target or take focus from it (E1/E5).</summary>
internal sealed class CoverWindow : IDisposable
{
    sealed class CoverForm(bool activate) : Form
    {
        protected override bool ShowWithoutActivation => !activate;
    }

    readonly Thread _thread;
    CoverForm? _form;
    readonly ManualResetEventSlim _shown = new();

    public CoverWindow(Native.RECT area, bool activate)
    {
        _thread = new Thread(() =>
        {
            _form = new CoverForm(activate)
            {
                FormBorderStyle = FormBorderStyle.None, TopMost = true, ShowInTaskbar = false, Text = "DeskSpike cover",
                StartPosition = FormStartPosition.Manual, BackColor = System.Drawing.Color.MediumPurple,
                Bounds = new System.Drawing.Rectangle(area.Left, area.Top, area.Width, area.Height),
            };
            _form.Shown += (_, _) => { if (activate) Guard.ForceForeground(_form.Handle); _shown.Set(); };
            Application.Run(_form);
        });
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.IsBackground = true;
        _thread.Start();
        _shown.Wait(3000);
        Thread.Sleep(300);
    }

    public IntPtr Handle => _form?.Handle ?? IntPtr.Zero;

    public void Dispose()
    {
        try { _form?.Invoke(() => _form.Close()); } catch (InvalidOperationException) { }
        _thread.Join(2000);
        Thread.Sleep(200);
    }
}
