using System;
using System.Diagnostics;
using System.Drawing;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

class App : Form
{
    const string Find = "$ErrorActionPreference='Stop'; $all = @(Get-PnpDevice -Class Display -PresentOnly); $g = $all | Where-Object InstanceId -like 'PCI\\VEN_10DE*' | Select-Object -First 1; ";
    const string Query = "try { " + Find + "if (-not $g) { 'NONE'; exit }; $c = [int]$g.ConfigManagerErrorCode; if ($c -eq 22) { 'OFF' } elseif ($c -eq 0) { $other = @($all | Where-Object { $_.InstanceId -match '^PCI.VEN_(8086|1002)' -and [int]$_.ConfigManagerErrorCode -eq 0 }); $v = Get-CimInstance Win32_VideoController | Where-Object PNPDeviceID -eq $g.InstanceId; if ($other.Count -eq 0) { 'NOIGPU' } elseif ($v.CurrentHorizontalResolution) { 'DISPLAY' } else { 'ON' } } else { 'CODE ' + $c } } catch { $_.Exception.Message; exit 1 }";

    NotifyIcon tray = new NotifyIcon();
    Label label = new Label();
    Button button = new Button();
    CheckBox startup = new CheckBox();
    Icon green = Dot(Color.LimeGreen), gray = Dot(Color.Gray), yellow = Dot(Color.Gold);
    string state = "";
    bool busy, quit;

    [STAThread]
    static void Main(string[] args)
    {
        if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
        {
            MessageBox.Show("Please run GPUSwitch as administrator.", "GPUSwitch");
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
        ClientSize = new Size(300, 200);
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        label.SetBounds(10, 10, 280, 75);
        label.TextAlign = ContentAlignment.MiddleCenter;
        button.SetBounds(60, 95, 180, 55);
        button.Font = new Font("Segoe UI", 13, FontStyle.Bold);
        button.ForeColor = Color.White;
        button.FlatStyle = FlatStyle.Flat;
        button.Click += async delegate { await Toggle(); };
        startup.Text = "Start with Windows";
        startup.SetBounds(80, 165, 180, 25);
        startup.Click += async delegate { await SetStartup(); };
        Controls.AddRange(new Control[] { label, button, startup });

        ContextMenu menu = new ContextMenu();
        menu.MenuItems.Add("Open", delegate { Popup(); });
        menu.MenuItems.Add("Exit", delegate {
            if (busy) { MessageBox.Show("Please wait for the current operation.", Text); return; }
            quit = true; tray.Visible = false; Application.Exit();
        });
        tray.ContextMenu = menu;
        tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Popup(); };
        tray.Icon = gray;
        tray.Visible = true;
        Init();
    }

    static Icon Dot(Color c)
    {
        using (Bitmap b = new Bitmap(16, 16))
        {
            using (Graphics g = Graphics.FromImage(b))
            using (Brush brush = new SolidBrush(c))
                g.FillEllipse(brush, 1, 1, 14, 14);
            return Icon.FromHandle(b.GetHicon());
        }
    }

    // Item1 = success, Item2 = output or error message
    static Task<Tuple<bool, string>> Run(string script, int timeoutMs)
    {
        return Task.Run(() =>
        {
            try
            {
                ProcessStartInfo p = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -Command \"" + script + "\"");
                p.UseShellExecute = false;
                p.CreateNoWindow = true;
                p.RedirectStandardOutput = true;
                using (Process proc = Process.Start(p))
                {
                    Task<string> output = proc.StandardOutput.ReadToEndAsync();
                    if (!proc.WaitForExit(timeoutMs))
                    {
                        proc.Kill();
                        return Tuple.Create(false, "Timed out. Restart the laptop if the GPU does not respond.");
                    }
                    return Tuple.Create(proc.ExitCode == 0, output.Result.Trim());
                }
            }
            catch (Exception ex) { return Tuple.Create(false, ex.Message); }
        });
    }

    void SetBusy(bool value)
    {
        busy = value;
        button.Enabled = startup.Enabled = !value;
        if (value) button.Text = "Please wait...";
    }

    async void Init()
    {
        SetBusy(true);
        var task = await Run("if (Get-ScheduledTask -TaskName 'GPUSwitch' -ErrorAction SilentlyContinue) { 'YES' }", 15000);
        startup.Checked = task.Item2 == "YES";
        await Update_();
        SetBusy(false);
        Show_();
    }

    async Task Update_()
    {
        var r = await Run(Query, 20000);
        state = r.Item1 ? r.Item2 : "FAIL " + r.Item2;
    }

    void Show_()
    {
        bool on = state == "ON", off = state == "OFF";
        if (on) label.Text = "NVIDIA GPU is ON";
        else if (off) label.Text = "NVIDIA GPU is OFF";
        else if (state == "DISPLAY") label.Text = "GPU is ON and driving a display.\nUnplug external monitors or use hybrid mode.";
        else if (state == "NOIGPU") label.Text = "GPU is ON. No working Intel/AMD graphics found,\nso turning it off is not supported.";
        else if (state == "NONE") label.Text = "No NVIDIA GPU found.";
        else label.Text = "GPU status unknown:\n" + state;
        button.Text = off ? "Turn ON" : on ? "Turn OFF" : "Unavailable";
        button.Enabled = on || off;
        button.BackColor = off ? Color.SeaGreen : on ? Color.Firebrick : Color.Gray;
        tray.Icon = off ? gray : (on || state == "DISPLAY" || state == "NOIGPU") ? green : yellow;
        tray.Text = off ? "GPUSwitch: OFF" : tray.Icon == green ? "GPUSwitch: ON" : "GPUSwitch: check status";
    }

    async Task Toggle()
    {
        if (busy) return;
        SetBusy(true);
        string wanted = state;
        await Update_();   // check again right before changing anything
        if (state == wanted && (state == "ON" || state == "OFF"))
        {
            bool enable = state == "OFF";
            string script = "try { " + Find
                + (enable ? "Enable-PnpDevice" : "Disable-PnpDevice") + " -InstanceId $g.InstanceId -Confirm:$false; "
                + "foreach ($i in 1..10) { Start-Sleep 1; if ([int](Get-PnpDevice -InstanceId $g.InstanceId).ConfigManagerErrorCode -eq " + (enable ? "0" : "22") + ") { exit 0 } }; "
                + "'Windows did not change the GPU state. A restart may be needed.'; exit 1 } catch { $_.Exception.Message; exit 1 }";
            var r = await Run(script, 45000);
            await Update_();
            if (!r.Item1) MessageBox.Show(this, "Could not switch the GPU:\n" + r.Item2, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        SetBusy(false);
        Show_();
    }

    async Task SetStartup()
    {
        if (busy) return;
        bool want = startup.Checked;
        SetBusy(true);
        string exe = Application.ExecutablePath.Replace("'", "''");
        string script = want
            ? "$u = [Security.Principal.WindowsIdentity]::GetCurrent().Name; Register-ScheduledTask -TaskName 'GPUSwitch' -Force -Action (New-ScheduledTaskAction -Execute '" + exe + "' -Argument '/tray') -Trigger (New-ScheduledTaskTrigger -AtLogOn -User $u) -Principal (New-ScheduledTaskPrincipal -UserId $u -RunLevel Highest) -Settings (New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit 0)"
            : "Unregister-ScheduledTask -TaskName 'GPUSwitch' -Confirm:$false";
        var r = await Run("try { $ErrorActionPreference='Stop'; " + script + " } catch { $_.Exception.Message; exit 1 }", 20000);
        if (!r.Item1)
        {
            startup.Checked = !want;
            MessageBox.Show(this, "Could not change the startup setting:\n" + r.Item2, Text);
        }
        SetBusy(false);
        Show_();
    }

    async void Popup()
    {
        Rectangle a = Screen.PrimaryScreen.WorkingArea;
        Show();
        Location = new Point(a.Right - Width - 10, a.Bottom - Height - 10);
        Activate();
        if (busy) return;
        SetBusy(true);
        await Update_();
        SetBusy(false);
        Show_();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!quit && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        base.OnFormClosing(e);
    }
}
