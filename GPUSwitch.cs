using System;
using System.Diagnostics;
using System.Drawing;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

class App : Form
{
    const string Find = "$ErrorActionPreference='Stop'; $g = Get-PnpDevice -Class Display | Where-Object FriendlyName -like '*NVIDIA*' | Select-Object -First 1; ";
    NotifyIcon tray = new NotifyIcon();
    Label label = new Label();
    Button button = new Button();
    CheckBox startup = new CheckBox();
    bool off, quit;

    [STAThread]
    static void Main(string[] args)
    {
        if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
        {
            try { Process.Start(new ProcessStartInfo(Application.ExecutablePath) { Verb = "runas", UseShellExecute = true }); }
            catch { }
            return;
        }
        bool first;
        using (new Mutex(true, "GPUSwitchTray", out first))
        {
            if (!first) return;
            Application.EnableVisualStyles();
            App app = new App();
            if (args.Length == 0) app.Popup();
            Application.Run();
        }
    }

    App()
    {
        Text = "GPUSwitch";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        ClientSize = new Size(260, 170);
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        label.SetBounds(10, 10, 240, 40);
        label.TextAlign = ContentAlignment.MiddleCenter;
        button.SetBounds(40, 60, 180, 55);
        button.Font = new Font("Segoe UI", 13, FontStyle.Bold);
        button.ForeColor = Color.White;
        button.FlatStyle = FlatStyle.Flat;
        button.Click += delegate { Toggle(); };
        startup.Text = "Start with Windows";
        startup.SetBounds(60, 130, 180, 25);
        string o;
        startup.Checked = Run("Get-ScheduledTask -TaskName 'GPUSwitch' -ErrorAction Stop", out o);
        startup.CheckedChanged += delegate { SetStartup(); };
        Controls.AddRange(new Control[] { label, button, startup });

        ContextMenu menu = new ContextMenu();
        menu.MenuItems.Add("Open", delegate { Popup(); });
        menu.MenuItems.Add("Exit", delegate { quit = true; tray.Visible = false; Application.Exit(); });
        tray.ContextMenu = menu;
        tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Popup(); };
        Refresh_();
        tray.Visible = true;
    }

    static bool Run(string script, out string output)
    {
        ProcessStartInfo p = new ProcessStartInfo("powershell.exe", "-NoProfile -Command \"" + script + "\"");
        p.UseShellExecute = false;
        p.CreateNoWindow = true;
        p.RedirectStandardOutput = true;
        using (Process proc = Process.Start(p))
        {
            output = proc.StandardOutput.ReadToEnd().Trim();
            proc.WaitForExit();
            return proc.ExitCode == 0;
        }
    }

    void Refresh_()
    {
        string state;
        bool ok = Run(Find + "if (-not $g) { 'NONE' } elseif ($g.ConfigManagerErrorCode -eq 'CM_PROB_DISABLED') { 'OFF' } else { 'ON' }", out state);
        bool found = ok && (state == "ON" || state == "OFF");
        off = state == "OFF";
        label.Text = found ? "RTX GPU is " + state : "NVIDIA GPU not found";
        button.Text = off ? "Turn ON" : "Turn OFF";
        button.Enabled = found;
        Color c = !found ? Color.Gray : off ? Color.Gray : Color.LimeGreen;
        button.BackColor = off ? Color.SeaGreen : Color.Firebrick;
        using (Bitmap b = new Bitmap(16, 16))
        {
            using (Graphics g = Graphics.FromImage(b))
            using (Brush brush = new SolidBrush(c))
                g.FillEllipse(brush, 1, 1, 14, 14);
            tray.Icon = Icon.FromHandle(b.GetHicon());
        }
        tray.Text = label.Text;
    }

    void Toggle()
    {
        button.Enabled = false;
        button.Text = "Please wait...";
        Application.DoEvents();
        string o;
        string action = off ? "Enable-PnpDevice" : "Disable-PnpDevice";
        if (!Run(Find + action + " -InstanceId $g.InstanceId -Confirm:$false", out o))
            MessageBox.Show("Could not switch the GPU. Close apps using it and try again.", Text);
        Thread.Sleep(1000);
        Refresh_();
    }

    void SetStartup()
    {
        string exe = Application.ExecutablePath.Replace("'", "''");
        string script = startup.Checked
            ? "$ErrorActionPreference='Stop'; $u = [Security.Principal.WindowsIdentity]::GetCurrent().Name; Register-ScheduledTask -TaskName 'GPUSwitch' -Force -Action (New-ScheduledTaskAction -Execute '" + exe + "' -Argument '/tray') -Trigger (New-ScheduledTaskTrigger -AtLogOn -User $u) -Principal (New-ScheduledTaskPrincipal -UserId $u -RunLevel Highest) -Settings (New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit 0)"
            : "Unregister-ScheduledTask -TaskName 'GPUSwitch' -Confirm:$false -ErrorAction Stop";
        string o;
        if (!Run(script, out o)) MessageBox.Show("Could not change the startup setting.", Text);
    }

    void Popup()
    {
        Rectangle a = Screen.PrimaryScreen.WorkingArea;
        Show();
        Location = new Point(a.Right - Width - 10, a.Bottom - Height - 10);
        Activate();
        Refresh_();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!quit && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        base.OnFormClosing(e);
    }
}
