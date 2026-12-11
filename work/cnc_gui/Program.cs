using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Net;
using System.Web.Script.Serialization;
using System.Windows.Automation;
using System.Windows.Forms;

static class Program
{
    [STAThread] static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
    }
}

class BrowserWindow
{
    public IntPtr Handle;
    public string Process;
    public string Title;
    public override string ToString() { return "[" + Process + "] " + Title; }
}

class OrderNotice : Form
{
    protected override bool ShowWithoutActivation { get { return true; } }
}

class MainForm : Form
{
    static readonly string AppVersion = typeof(MainForm).Assembly.GetName().Version.ToString(3);
    const string ReleasesApi = "https://api.github.com/repos/XingChen99999/cnc-order-helper/releases/latest";
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] static extern IntPtr SetActiveWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, uint x, uint y, uint data, UIntPtr extra);
    delegate bool EnumWindowsCallback(IntPtr hWnd, IntPtr lParam);

    CheckBox standardBrowsers = new CheckBox(), otherBrowsers = new CheckBox();
    FlowLayoutPanel mode = new FlowLayoutPanel();
    RadioButton automaticMode = new RadioButton(), customMode = new RadioButton();
    CheckedListBox windowBox = new CheckedListBox();
    FlowLayoutPanel customTime = new FlowLayoutPanel();
    TextBox customHour = new TextBox(), customMinute = new TextBox();
    Button findOpenWindow = new Button(), testFlowButton = new Button(), start = new Button(), stop = new Button();
    Button updateButton = new Button();
    Label countdown = new Label(), status = new Label();
    TextBox log = new TextBox();
    System.Windows.Forms.Timer uiTimer = new System.Windows.Forms.Timer();
    CancellationTokenSource cts;
    bool running = false;
    bool scheduledRun;
    bool termsHandled = false;
    bool orderSubmitHandled = false;
    int quoteSelectionSteps;
    int feedbackChecks = 0;
    const int FastFeedbackChecks = 4;
    const int MaxFeedbackChecks = 16;
    int runId = 0;
    Queue<BrowserWindow> pendingWindows = new Queue<BrowserWindow>();
    List<BrowserWindow> scheduledWindows;

    DateTime target;
    DateTime batchTime;

    public MainForm()
    {
        Text = "CNC 样品定时助手 v" + AppVersion;
        Width = 930; Height = 720; MinimumSize = new Size(900, 650);
        StartPosition = FormStartPosition.CenterScreen; TopMost = true;
        BackColor = Color.FromArgb(241, 245, 249);
        ForeColor = Color.FromArgb(26, 43, 62);
        DoubleBuffered = true;
        Font = new Font("Microsoft YaHei UI", 10F);
        Build();
        RefreshWindows();
        uiTimer.Interval = 200;
        uiTimer.Tick += (s, e) => UpdateCountdown();
        uiTimer.Start();
        Shown += async (s, e) => await CheckForUpdates(false);
    }

    async Task CheckForUpdates(bool manual)
    {
        if (manual)
        {
            updateButton.Enabled = false;
            updateButton.Text = "正在检查…";
        }
        else
        {
            await Task.Delay(1600);
        }

        try
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            ReleaseInfo release = await Task.Run(new Func<ReleaseInfo>(LoadLatestRelease));
            Version current, latest;
            if (!Version.TryParse(AppVersion, out current) ||
                !Version.TryParse(release.Version, out latest))
                throw new InvalidOperationException("版本号格式无效。");
            if (latest <= current)
            {
                if (manual && !IsDisposed)
                    MessageBox.Show(this, "当前已经是最新版本 v" + AppVersion + "。",
                        "检查更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Say("发现新版本 v" + release.Version + "。");
            var answer = MessageBox.Show(
                "发现 CNC 助手新版本 v" + release.Version + "，当前版本 v" + AppVersion +
                "。\n\n点击“是”后会下载更新，校验成功后替换当前程序并自动重新打开。",
                "发现新版本", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (answer != DialogResult.Yes) return;
            if (running)
            {
                MessageBox.Show("请先停止当前运行，再安装更新。", "暂不能更新",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string downloaded = await Task.Run(new Func<string>(() => DownloadAndVerify(release)));
            if (running || IsDisposed) { File.Delete(downloaded); return; }
            StartSelfUpdate(downloaded, release.Version);
        }
        catch (WebException ex)
        {
            string message = "检查更新失败：" + ex.Status + "。";
            Say((manual ? "手动" : "自动") + message);
            if (manual && !IsDisposed)
                MessageBox.Show(this, message, "检查更新失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            string message = "检查更新失败：" + ex.Message;
            Say((manual ? "手动" : "自动") + message);
            if (manual && !IsDisposed)
                MessageBox.Show(this, message, "检查更新失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            if (manual && !IsDisposed)
            {
                updateButton.Text = "检测更新并下载最新";
                updateButton.Enabled = true;
            }
        }
    }

    sealed class ReleaseInfo
    {
        public string Version;
        public string Url;
        public string Sha256;
    }

    ReleaseInfo LoadLatestRelease()
    {
        using (var client = new WebClient())
        {
            client.Headers[HttpRequestHeader.UserAgent] = "CncOrderHelper/" + AppVersion;
            client.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
            string json = client.DownloadString(ReleasesApi);
            var serializer = new JavaScriptSerializer();
            var release = serializer.Deserialize<Dictionary<string, object>>(json);
            string tag = Convert.ToString(release["tag_name"]);
            var assets = release["assets"] as System.Collections.IEnumerable;
            if (assets == null)
                throw new InvalidOperationException("GitHub Release 附件列表格式无效。");
            foreach (object item in assets)
            {
                var asset = item as Dictionary<string, object>;
                if (asset == null) continue;
                if (!string.Equals(Convert.ToString(asset["name"]), "CncOrderHelper.exe",
                    StringComparison.OrdinalIgnoreCase)) continue;
                string digest = asset.ContainsKey("digest") ? Convert.ToString(asset["digest"]) : "";
                if (!digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Release 未提供 SHA-256 摘要，已取消更新。");
                return new ReleaseInfo
                {
                    Version = tag.TrimStart('v', 'V'),
                    Url = Convert.ToString(asset["browser_download_url"]),
                    Sha256 = digest.Substring("sha256:".Length)
                };
            }
            throw new InvalidOperationException("最新 Release 中没有 CncOrderHelper.exe。");
        }
    }

    string DownloadAndVerify(ReleaseInfo release)
    {
        string path = Application.ExecutablePath + "." + Guid.NewGuid().ToString("N") + ".update";
        using (var client = new WebClient())
        {
            client.Headers[HttpRequestHeader.UserAgent] = "CncOrderHelper/" + AppVersion;
            client.DownloadFile(release.Url, path);
        }
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(path))
        {
            string actual = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            if (!string.Equals(actual, release.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(path);
                throw new InvalidOperationException("更新文件 SHA-256 校验失败，未安装。");
            }
        }
        return path;
    }

    void StartSelfUpdate(string downloaded, string version)
    {
        string target = Application.ExecutablePath;
        string expectedSha256;
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(downloaded))
            expectedSha256 = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        string script = Path.Combine(Path.GetTempPath(), "CncOrderHelper-update-" +
            Guid.NewGuid().ToString("N") + ".ps1");
        string readyPath = script + ".ready";
        string logDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CncOrderHelper");
        Directory.CreateDirectory(logDirectory);
        string logPath = Path.Combine(logDirectory, "update.log");
        File.WriteAllText(script,
            "param([int]$WaitPid,[string]$Downloaded,[string]$Target,[string]$ExpectedSha256,[string]$Version,[string]$LogPath,[string]$ReadyPath)\r\n" +
            "$ErrorActionPreference = 'Stop'\r\n" +
            "function Log([string]$m) { Add-Content -LiteralPath $LogPath -Encoding UTF8 -Value ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' ' + $m) }\r\n" +
            "try {\r\n" +
            "  Log ('开始安装 v' + $Version)\r\n" +
            "  [IO.File]::WriteAllText($ReadyPath, 'ready')\r\n" +
            "  Wait-Process -Id $WaitPid -Timeout 60 -ErrorAction Stop\r\n" +
            "  $actual = (Get-FileHash -LiteralPath $Downloaded -Algorithm SHA256).Hash.ToLowerInvariant()\r\n" +
            "  if ($actual -ne $ExpectedSha256) { throw '下载文件哈希不匹配' }\r\n" +
            "  $backup = $Target + '.previous'\r\n" +
            "  if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Force }\r\n" +
            "  [IO.File]::Replace($Downloaded, $Target, $backup)\r\n" +
            "  Log '程序替换成功，正在启动新版'\r\n" +
            "  $proc = Start-Process -FilePath $Target -WorkingDirectory ([IO.Path]::GetDirectoryName($Target)) -PassThru\r\n" +
            "  Start-Sleep -Seconds 3\r\n" +
            "  if ($proc.HasExited) { throw ('新版启动后立即退出，退出码 ' + $proc.ExitCode) }\r\n" +
            "  Log ('新版启动成功，进程号 ' + $proc.Id)\r\n" +
            "  if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Force }\r\n" +
            "} catch {\r\n" +
            "  Log ('安装失败：' + $_.Exception.Message)\r\n" +
            "  $backup = $Target + '.previous'\r\n" +
            "  if (Test-Path -LiteralPath $backup) { Copy-Item -LiteralPath $backup -Destination $Target -Force; Log '已恢复旧版程序'; Start-Process -FilePath $Target -WorkingDirectory ([IO.Path]::GetDirectoryName($Target)) }\r\n" +
            "  Add-Type -AssemblyName System.Windows.Forms\r\n" +
            "  [Windows.Forms.MessageBox]::Show(('更新未完成，已尝试恢复旧版。日志：' + $LogPath), 'CNC 助手更新') | Out-Null\r\n" +
            "}\r\n" +
            "Remove-Item -LiteralPath $PSCommandPath -Force\r\n" +
            "Remove-Item -LiteralPath $ReadyPath -Force -ErrorAction SilentlyContinue\r\n",
            new UTF8Encoding(true));
        string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
            @"WindowsPowerShell\v1.0\powershell.exe");
        string args = "-NoProfile -WindowStyle Hidden -File " + QuoteArgument(script) +
            " -WaitPid " + Process.GetCurrentProcess().Id +
            " -Downloaded " + QuoteArgument(downloaded) +
            " -Target " + QuoteArgument(target) +
            " -ExpectedSha256 " + QuoteArgument(expectedSha256) +
            " -Version " + QuoteArgument(version) +
            " -LogPath " + QuoteArgument(logPath) +
            " -ReadyPath " + QuoteArgument(readyPath);
        var startInfo = new ProcessStartInfo
        {
            FileName = powershell,
            Arguments = args,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        var installer = Process.Start(startInfo);
        if (installer == null)
            throw new InvalidOperationException("无法启动更新安装器；当前程序仍保持打开。");
        bool ready = false;
        for (int attempt = 0; attempt < 200; attempt++)
        {
            if (File.Exists(readyPath)) { ready = true; break; }
            if (installer.HasExited) break;
            Thread.Sleep(100);
        }
        if (!ready)
        {
            try { if (!installer.HasExited) installer.Kill(); } catch { }
            try { File.Delete(script); } catch { }
            try { File.Delete(readyPath); } catch { }
            string failure = installer.HasExited
                ? "更新安装器已退出，退出码 " + installer.ExitCode
                : "更新安装器启动确认超时";
            throw new InvalidOperationException(failure + "；当前版本保持运行，请稍后重试。");
        }
        Application.Exit();
    }

    static string QuoteArgument(string value)
    {
        return "\"" + value.Replace("\"", "\\\"") + "\"";
    }

    void Build()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24, 68, 24, 24), ColumnCount = 3, RowCount = 9, BackColor = BackColor };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);
        var pin = new Button { Text = TopMost ? "取消置顶" : "置顶" };
        StyleButton(pin, Color.FromArgb(222, 235, 240), Color.FromArgb(30, 60, 70), 105);
        Controls.Add(pin);
        pin.Location = new Point(ClientSize.Width - pin.Width - 24, 16);
        pin.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        pin.BringToFront();
        pin.Click += (s, e) =>
        {
            TopMost = !TopMost;
            pin.Text = TopMost ? "取消置顶" : "置顶";
        };
        updateButton.Text = "检测更新并下载最新";
        StyleButton(updateButton, Color.FromArgb(222, 235, 240),
            Color.FromArgb(30, 60, 70), 210);
        updateButton.Location = new Point(pin.Left - updateButton.Width - 8, 16);
        updateButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        updateButton.Click += async (s, e) => await CheckForUpdates(true);
        Controls.Add(updateButton);
        updateButton.BringToFront();

        AddLabel(root, "浏览器", 0);
        var browserChoices = new FlowLayoutPanel { Anchor = AnchorStyles.Left, AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        standardBrowsers.Text = "Chrome / Edge";
        otherBrowsers.Text = "其他浏览器（含 Simprint）";
        foreach (var choice in new[] { standardBrowsers, otherBrowsers })
        {
            choice.AutoSize = true;
            choice.Checked = true;
            choice.Margin = new Padding(0, 0, 20, 0);
            choice.CheckedChanged += (s, e) => RefreshWindows();
            browserChoices.Controls.Add(choice);
        }
        var openSampling = new Button { Text = "打开嘉立创CNC打样" };
        StyleButton(openSampling, Color.FromArgb(222, 235, 240), Color.FromArgb(30, 60, 70), 185);
        openSampling.Click += (s, e) => OpenSamplingPage();
        root.Controls.Add(browserChoices, 1, 0);
        root.Controls.Add(openSampling, 2, 0);

        AddLabel(root, "窗口", 1);
        windowBox.CheckOnClick = true;
        windowBox.Dock = DockStyle.Fill;
        windowBox.Margin = new Padding(0, 4, 12, 4);
        windowBox.HorizontalScrollbar = true;
        windowBox.BorderStyle = BorderStyle.None;
        windowBox.BackColor = Color.White;
        windowBox.IntegralHeight = false; windowBox.Height = 100;
        findOpenWindow.Text = "查找并打开嘉立创窗口";
        StyleButton(findOpenWindow, Color.FromArgb(18, 139, 100), Color.White, 185);
        findOpenWindow.Click += (s, e) => FindAndOpenWindow();
        root.Controls.Add(FrameField(windowBox, AnchorStyles.None, DockStyle.Fill), 1, 1);
        root.Controls.Add(findOpenWindow, 2, 1);

        AddLabel(root, "运行方式", 2);
        mode.AutoSize = true;
        mode.WrapContents = false;
        mode.Anchor = AnchorStyles.Left;
        mode.Margin = Padding.Empty;
        automaticMode.Text = "自动（09:00、15:00）";
        customMode.Text = "自选";
        foreach (var choice in new[] { automaticMode, customMode })
        {
            choice.AutoSize = true;
            choice.Margin = new Padding(0, 0, 20, 0);
            mode.Controls.Add(choice);
        }
        automaticMode.Checked = true;
        customMode.CheckedChanged += (s, e) => customTime.Enabled = customMode.Checked;
        root.Controls.Add(mode, 1, 2);

        AddLabel(root, "运行时间", 3);
        customTime.AutoSize = true;
        customTime.WrapContents = false;
        customTime.Anchor = AnchorStyles.Left;
        customTime.Margin = Padding.Empty;
        customTime.Enabled = false;
        var hour = BuildTimeField(customHour, "09", "小时");
        var minute = BuildTimeField(customMinute, "00", "分钟");
        customTime.Controls.Add(hour);
        customTime.Controls.Add(new Label { Text = ":", Size = new Size(22, hour.Height),
            TextAlign = ContentAlignment.MiddleCenter, Margin = Padding.Empty });
        customTime.Controls.Add(minute);
        root.Controls.Add(customTime, 1, 3);

        AddLabel(root, "倒计时", 4);
        countdown.Text = "未启动"; countdown.Font = new Font(Font.FontFamily, 28, FontStyle.Bold);
        countdown.ForeColor = Color.FromArgb(12, 112, 83); countdown.TextAlign = ContentAlignment.MiddleLeft;
        countdown.Dock = DockStyle.Fill; countdown.AutoSize = false;
        root.Controls.Add(countdown, 1, 4);
        root.SetColumnSpan(countdown, 2);

        AddLabel(root, "操作", 5);
        var actions = new FlowLayoutPanel { Anchor = AnchorStyles.Left, AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        start.Text = "启动"; stop.Text = "停止"; stop.Enabled = false;
        start.Click += (s, e) => StartWaiting();
        stop.Click += (s, e) => StopWaiting();
        StyleButton(start, Color.FromArgb(18, 139, 100), Color.White, 150);
        StyleButton(stop, Color.FromArgb(250, 231, 231), Color.FromArgb(153, 42, 42), 150);
        testFlowButton.Text = "立即下单";
        testFlowButton.Click += (s, e) => StartImmediateTest();
        StyleButton(testFlowButton, Color.FromArgb(235, 229, 250), Color.FromArgb(69, 50, 116), 150);
        actions.Controls.AddRange(new Control[] { start, stop, testFlowButton });
        root.Controls.Add(actions, 1, 5);
        root.SetColumnSpan(actions, 2);

        AddLabel(root, "状态", 6);
        status.Text = "准备好嘉立创页面后，勾选要运行的窗口。";
        status.Dock = DockStyle.Fill;
        status.TextAlign = ContentAlignment.MiddleLeft;
        status.AutoEllipsis = true;
        root.Controls.Add(status, 1, 6);
        root.SetColumnSpan(status, 2);

        AddLabel(root, "运行日志", 7);
        var clearLog = new Button { Text = "清除日志" };
        StyleButton(clearLog, Color.FromArgb(222, 235, 240), Color.FromArgb(30, 60, 70), 105);
        clearLog.Click += (s, e) => log.Clear();
        clearLog.Anchor = AnchorStyles.Right;
        root.Controls.Add(clearLog, 2, 7);
        log.Multiline = true; log.ReadOnly = true; log.ScrollBars = ScrollBars.Vertical;
        log.Dock = DockStyle.Fill; log.Font = new Font("Consolas", 9.5F);
        log.BackColor = Color.White;
        log.ForeColor = ForeColor;
        log.Margin = Padding.Empty;
        log.BorderStyle = BorderStyle.None;
        var logFrame = FrameField(log, AnchorStyles.None, DockStyle.Fill);
        root.Controls.Add(logFrame, 0, 8);
        root.SetColumnSpan(logFrame, 3);
    }

    void OpenSamplingPage()
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://www.jlc-cnc.com/cncOrder/#/salesPromotion")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex) { Say("无法打开嘉立创CNC打样页面：" + ex.Message); }
    }

    void StyleButton(Button b, Color back, Color fore, int width)
    {
        b.BackColor = back; b.ForeColor = fore; b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0; b.Font = new Font(Font.FontFamily, 10F, FontStyle.Bold);
        b.Size = new Size(width, 38); b.Margin = new Padding(0, 0, 10, 0);
        b.Anchor = AnchorStyles.Left; b.Cursor = Cursors.Hand;
        b.FlatAppearance.MouseOverBackColor = ControlPaint.Light(back, 0.15f);
        RoundCorners(b);
    }

    Panel BuildTimeField(TextBox input, string value, string label)
    {
        input.Font = Font;
        input.Text = value;
        input.AccessibleName = label;
        input.MaxLength = 2;
        input.Width = 54;
        input.Margin = Padding.Empty;
        input.TextAlign = HorizontalAlignment.Center;
        input.BorderStyle = BorderStyle.None;
        return FrameField(input, AnchorStyles.None);
    }

    Panel FrameField(Control field, AnchorStyles anchor, DockStyle dock = DockStyle.None)
    {
        var frame = new Panel
        {
            Anchor = anchor,
            Dock = dock,
            Margin = field.Margin,
            Padding = new Padding(7, 3, 7, 3),
            Size = new Size(field.Width + 14, (field is ComboBox ? ((ComboBox)field).PreferredHeight : field.Height) + 8),
            BackColor = Color.White
        };
        field.Margin = Padding.Empty;
        if (field is TextBox && !((TextBox)field).Multiline)
        {
            var picker = (TextBox)field;
            frame.Layout += (sender, args) =>
            {
                int height = Math.Max(picker.PreferredHeight, picker.Height);
                picker.SetBounds(7, Math.Max(2, (frame.ClientSize.Height - height) / 2),
                    Math.Max(1, frame.ClientSize.Width - 14), height);
            };
        }
        else field.Dock = DockStyle.Fill;
        frame.Controls.Add(field);
        frame.Paint += (sender, args) =>
        {
            int right = frame.ClientSize.Width - 1;
            int bottom = frame.ClientSize.Height - 1;
            const int diameter = 10;
            if (right < diameter || bottom < diameter) return;
            args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = new GraphicsPath())
            using (var pen = new Pen(Color.FromArgb(156, 171, 188)))
            {
                path.AddArc(0, 0, diameter, diameter, 180, 90);
                path.AddArc(right - diameter, 0, diameter, diameter, 270, 90);
                path.AddArc(right - diameter, bottom - diameter, diameter, diameter, 0, 90);
                path.AddArc(0, bottom - diameter, diameter, diameter, 90, 90);
                path.CloseFigure();
                args.Graphics.DrawPath(pen, path);
            }
        };
        frame.SizeChanged += (sender, args) => frame.Invalidate();
        return frame;
    }

    void RoundCorners(Control control)
    {
        EventHandler update = (sender, args) =>
        {
            int diameter = Math.Min(10, Math.Min(control.Width, control.Height));
            if (diameter < 2) return;
            using (var path = new GraphicsPath())
            {
                int right = control.Width - diameter;
                int bottom = control.Height - diameter;
                path.AddArc(0, 0, diameter, diameter, 180, 90);
                path.AddArc(right, 0, diameter, diameter, 270, 90);
                path.AddArc(right, bottom, diameter, diameter, 0, 90);
                path.AddArc(0, bottom, diameter, diameter, 90, 90);
                path.CloseFigure();
                var previous = control.Region;
                control.Region = new Region(path);
                if (previous != null) previous.Dispose();
            }
        };
        control.SizeChanged += update;
        update(control, EventArgs.Empty);
    }

    void AddLabel(TableLayoutPanel p, string text, int row)
    {
        p.Controls.Add(new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = Padding.Empty }, 0, row);
    }

    void Say(string message)
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(new Action(() => Say(message))); return; }
        log.AppendText(DateTime.Now.ToString("HH:mm:ss.fff") + "  " + message + Environment.NewLine);
        status.Text = message;
    }

    List<BrowserWindow> FindWindows(bool searchTabs = false)
    {
        var found = new List<BrowserWindow>();
        EnumWindowsCallback callback = (handle, parameter) =>
        {
            try
            {
                if (!IsWindowVisible(handle)) return true;
                var titleBuffer = new StringBuilder(1024);
                GetWindowText(handle, titleBuffer, titleBuffer.Capacity);
                string title = titleBuffer.ToString();
                if (string.IsNullOrWhiteSpace(title)) return true;
                uint processId;
                GetWindowThreadProcessId(handle, out processId);
                string processName = "浏览器窗口";
                try { processName = Process.GetProcessById((int)processId).ProcessName; } catch { }
                string lower = processName.ToLowerInvariant();
                bool standard = lower == "chrome" || lower == "msedge";
                if (standard ? !standardBrowsers.Checked : !otherBrowsers.Checked) return true;
                if (!title.Contains("嘉立创"))
                {
                    if (!searchTabs || !SelectSamplingTab(handle)) return true;
                    titleBuffer.Clear();
                    GetWindowText(handle, titleBuffer, titleBuffer.Capacity);
                    title = titleBuffer.ToString();
                    if (!title.Contains("嘉立创")) return true;
                }
                found.Add(new BrowserWindow { Handle = handle, Process = processName, Title = title });
            }
            catch { }
            return true;
        };
        EnumWindows(callback, IntPtr.Zero);
        return found;
    }

    bool SelectSamplingTab(IntPtr handle)
    {
        var window = AutomationElement.FromHandle(handle);
        var tabs = window.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
        foreach (AutomationElement tab in tabs)
        {
            var name = tab.Current.Name ?? "";
            object pattern;
            if (!name.Contains("嘉立创") ||
                name.IndexOf("CNC", StringComparison.OrdinalIgnoreCase) < 0 ||
                !tab.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pattern)) continue;
            ((SelectionItemPattern)pattern).Select();
            for (int attempt = 0; attempt < 8; attempt++)
            {
                var title = new StringBuilder(1024);
                GetWindowText(handle, title, title.Capacity);
                if (title.ToString().Contains("嘉立创")) return true;
                Thread.Sleep(40);
            }
            return false;
        }
        return false;
    }

    void RefreshWindows(bool searchTabs = false)
    {
        var old = GetCheckedWindowHandles();
        ReplaceWindows(FindWindows(searchTabs), old);
    }

    HashSet<IntPtr> GetCheckedWindowHandles()
    {
        return new HashSet<IntPtr>(windowBox.CheckedItems.Cast<BrowserWindow>().Select(w => w.Handle));
    }

    void ReplaceWindows(List<BrowserWindow> windows, HashSet<IntPtr> old)
    {
        windowBox.Items.Clear();
        foreach (var w in windows)
        {
            int index = windowBox.Items.Add(w);
            if (old.Contains(w.Handle)) windowBox.SetItemChecked(index, true);
        }
        if (windowBox.CheckedItems.Count == 0 && windows.Count == 1)
            windowBox.SetItemChecked(0, true);
        Say("找到嘉立创窗口 " + windows.Count + " 个。勾选要运行的窗口。");
    }

    List<BrowserWindow> SelectedWindows()
    {
        var windows = windowBox.CheckedItems.Cast<BrowserWindow>().ToList();
        if (windows.Count == 0)
            throw new InvalidOperationException("请先勾选至少一个嘉立创窗口。");
        return windows;
    }

    async void FocusSelectedWindow()
    {
        try
        {
            var windows = SelectedWindows();
            var w = windows.FirstOrDefault(x => x == windowBox.SelectedItem) ?? windows[0];
            bool activated = await Task.Run(() =>
            {
                foreach (var item in windows)
                    if (IsIconic(item.Handle)) ShowWindowAsync(item.Handle, 9);
                return BringBrowserForward(w.Handle);
            });
            if (IsDisposed) return;
            if (activated) Say("已打开所勾选的窗口，当前前台：" + w.Process + "。");
            else Say("已请求恢复所勾选的窗口；未能将 " + w.Process + " 切到前台。");
        }
        catch (Exception ex) { Say("无法打开窗口：" + ex.Message); }
    }

    async void FindAndOpenWindow()
    {
        var current = windowBox.SelectedItem as BrowserWindow;
        var checkedHandles = GetCheckedWindowHandles();
        try
        {
            status.Text = "正在检查已打开浏览器的标签…";
            var windows = await Task.Run(new Func<List<BrowserWindow>>(() => FindWindows(true)));
            if (IsDisposed) return;
            ReplaceWindows(windows, checkedHandles);
        }
        catch (Exception ex)
        {
            Say("查找浏览器标签失败：" + ex.Message);
            return;
        }
        if (windowBox.Items.Count == 0)
        {
            Say("没有找到标题含“嘉立创”的窗口。请在目标浏览器切到嘉立创标签页后重试。");
            return;
        }
        for (int i = 0; current != null && i < windowBox.Items.Count; i++)
            if (((BrowserWindow)windowBox.Items[i]).Handle == current.Handle)
            {
                windowBox.SelectedIndex = i;
                break;
            }
        if (windowBox.CheckedItems.Count == 0)
        {
            var found = (BrowserWindow)(windowBox.SelectedItem ?? windowBox.Items[0]);
            var activated = BringBrowserForward(found.Handle);
            Say((activated ? "已切到嘉立创标签页。" : "已找到嘉立创窗口，但未能置前。") +
                " 请勾选要下单的窗口。");
            return;
        }
        FocusSelectedWindow();
    }

    void StartImmediateTest()
    {
        try
        {
            if (running && !testFlowButton.Enabled) return;
            var windows = SelectedWindows();
            if (cts != null) { cts.Cancel(); cts.Dispose(); }
            cts = new CancellationTokenSource();
            running = true;
            runId++;
            mode.Enabled = false; customTime.Enabled = false;
            start.Enabled = false; testFlowButton.Enabled = false; stop.Enabled = true;
            StartWindowBatch(windows);
        }
        catch (Exception ex)
        {
            Say("立即下单未启动：" + ex.Message);
            if (!scheduledRun) StopWaiting();
        }
    }

    AutomationElement GetDocument(BrowserWindow w)
    {
        var win = AutomationElement.FromHandle(w.Handle);
        var documents = win.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document))
            .Cast<AutomationElement>().Where(d => !d.Current.IsOffscreen).ToList();
        return documents.FirstOrDefault(d => d.Current.Name.Contains("嘉立创")) ?? documents.FirstOrDefault();
    }

    AutomationElement GetSubmitButton(BrowserWindow w)
    {
        var win = AutomationElement.FromHandle(w.Handle);
        var buttons = win.FindAll(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new OrCondition(new PropertyCondition(AutomationElement.NameProperty, "提交特价单"),
                            new PropertyCondition(AutomationElement.NameProperty, "提交免费单"))))
            .Cast<AutomationElement>().ToList();
        var visible = buttons.Where(b => !b.Current.IsOffscreen).ToList();
        if (buttons.Count == 0) Say("当前窗口未暴露名称匹配的特价单或免费单提交按钮。");
        else if (visible.Count == 0) Say("找到了提交按钮，但浏览器报告按钮不可见。");
        else if (!visible.Any(b => b.Current.IsEnabled)) Say("提交按钮可见，但当前不可用。");
        return visible.FirstOrDefault(b => b.Current.IsEnabled);
    }

    DateTime NextScheduledTime(DateTime after)
    {
        var candidates = new List<DateTime>();
        if (automaticMode.Checked)
        {
            for (int day = 0; day <= 1; day++)
            {
                candidates.Add(DateTime.Today.AddDays(day).AddHours(9));
                candidates.Add(DateTime.Today.AddDays(day).AddHours(15));
            }
        }
        else
        {
            TimeSpan timeOfDay;
            int hour, minute;
            if (!int.TryParse(customHour.Text, out hour) || hour < 0 || hour > 23 ||
                !int.TryParse(customMinute.Text, out minute) || minute < 0 || minute > 59)
                throw new InvalidOperationException("小时请输入 0–23，分钟请输入 0–59。");
            timeOfDay = new TimeSpan(hour, minute, 0);
            candidates.Add(DateTime.Today.Add(timeOfDay));
            candidates.Add(DateTime.Today.AddDays(1).Add(timeOfDay));
        }
        return candidates.Where(x => x > after).OrderBy(x => x).First();
    }

    void StartWaiting()
    {
        try
        {
            var windows = SelectedWindows();
            target = NextScheduledTime(DateTime.Now);
            cts = new CancellationTokenSource(); running = true;
            scheduledRun = true;
            scheduledWindows = windows;
            runId++;
            mode.Enabled = false; customTime.Enabled = false;
            start.Enabled = false; testFlowButton.Enabled = true; stop.Enabled = true;
            Say("已启动，下一次尝试：" + target.ToString("yyyy-MM-dd HH:mm:ss") + "。");
            QueueBatchAttempt(windows, target);
        }
        catch (Exception ex) { Say("启动失败：" + ex.Message); }
    }

    async void StartWindowBatch(List<BrowserWindow> windows)
    {
        batchTime = DateTime.Now;
        testFlowButton.Enabled = false;
        int batchId = runId;
        if (windows.Count > 1)
        {
            var token = cts.Token;
            try
            {
                var plans = await Task.Run(() =>
                {
                    var prepared = new List<FirstStepPlan>();
                    foreach (var window in windows)
                    {
                        token.ThrowIfCancellationRequested();
                        PrepareBrowser(window);
                        prepared.Add(PrepareFirstStep(window, token));
                    }
                    return prepared;
                });
                var results = await Task.WhenAll(plans.Select(plan => Task.Run(() =>
                    InvokeFirstStep(plan, token))));
                if (!running || batchId != runId) return;
                pendingWindows = new Queue<BrowserWindow>();
                for (int i = 0; i < windows.Count; i++)
                {
                    Say("[" + windows[i].Process + "] " + results[i].Item2);
                    if (results[i].Item1) pendingWindows.Enqueue(windows[i]);
                    else ShowOrderNotice(windows[i], results[i].Item2);
                }
                if (pendingWindows.Count == 0)
                    FinishAttempt(windows[0], "本轮没有可继续处理的窗口。", false);
                else
                    AttemptOnce(pendingWindows.Dequeue(), true);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (running && batchId == runId)
                    FinishAttempt(windows[0], "批次准备失败：" + ex.Message);
            }
            return;
        }
        pendingWindows = new Queue<BrowserWindow>(windows);
        var next = pendingWindows.Dequeue();
        AttemptOnce(next);
    }

    sealed class FirstStepPlan
    {
        public AutomationElement Button;
        public string Message;
        public bool Ready;
    }

    FirstStepPlan PrepareFirstStep(BrowserWindow window, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            var notice = FindNoticeButton(GetDocument(window));
            if (notice != null && !notice.Current.IsOffscreen)
                return new FirstStepPlan { Ready = true, Message = "说明弹窗已经打开。" };
            var button = GetSubmitButton(window);
            if (button == null)
                return new FirstStepPlan { Ready = false, Message = "未找到可用的特价单或免费单按钮。" };
            string name = button.Current.Name;
            return new FirstStepPlan { Ready = true, Button = button, Message = "已触发「" + name + "」。" };
        }
        catch (Exception ex)
        {
            return new FirstStepPlan { Ready = false, Message = "首步提交未完成：" + ex.Message };
        }
    }

    Tuple<bool, string> InvokeFirstStep(FirstStepPlan plan, CancellationToken token)
    {
        if (!plan.Ready) return Tuple.Create(false, plan.Message);
        if (plan.Button == null) return Tuple.Create(true, plan.Message);
        try
        {
            token.ThrowIfCancellationRequested();
            ((InvokePattern)plan.Button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            return Tuple.Create(true, plan.Message);
        }
        catch (Exception ex)
        {
            return Tuple.Create(false, "首步提交未完成：" + ex.Message);
        }
    }

    void QueueBatchAttempt(List<BrowserWindow> windows, DateTime when)
    {
        var token = cts.Token;
        int id = runId;
        Task.Run(async () =>
        {
            try
            {
                var preparationDelay = when.AddSeconds(-3) - DateTime.Now;
                if (preparationDelay > TimeSpan.Zero) await Task.Delay(preparationDelay, token);
                if (!token.IsCancellationRequested && !IsDisposed)
                    BeginInvoke(new Action(() =>
                    {
                        if (running && runId == id)
                            Task.Run(() => PrepareBrowser(windows[0]));
                    }));
                var delay = when - DateTime.Now;
                if (delay > TimeSpan.Zero) await Task.Delay(delay, token);
                if (!token.IsCancellationRequested && !IsDisposed)
                    BeginInvoke(new Action(() => { if (running && runId == id) StartWindowBatch(windows); }));
            }
            catch (TaskCanceledException) { }
        });
    }

    void AttemptOnce(BrowserWindow w, bool firstStepAlreadyHandled = false)
    {
        if (!running) return;
        int id = runId;
        Task.Run(() => AttemptOnceCore(w, firstStepAlreadyHandled, id));
    }

    void AttemptOnceCore(BrowserWindow w, bool firstStepAlreadyHandled, int id)
    {
        if (!running || id != runId) return;
        try
        {
            if (!IsWindowVisible(w.Handle))
                throw new Exception("目标浏览器窗口已关闭。");
            Say("处理窗口 " + w);
            quoteSelectionSteps = 0;
            if (!PrepareBrowser(w))
                throw new InvalidOperationException("无法把目标浏览器切到前台，本窗口未执行下单。");
            if (firstStepAlreadyHandled)
            {
                termsHandled = false;
                orderSubmitHandled = false;
                feedbackChecks = 0;
                QueueFeedback(w);
                return;
            }
            var notice = FindNoticeButton(GetDocument(w));
            if (notice != null && !notice.Current.IsOffscreen)
            {
                termsHandled = false;
                orderSubmitHandled = false;
                feedbackChecks = 0;
                Say("检测到已打开的温馨提示，从说明确认开始本轮。");
                QueueFeedback(w);
                return;
            }
            if (!running || id != runId) return;
            var button = GetSubmitButton(w);
            if (button == null || !button.Current.IsEnabled)
                throw new Exception("到点时没有可用的特价单或免费单提交按钮。");
            if (!running || id != runId) return;
            termsHandled = false; orderSubmitHandled = false; feedbackChecks = 0;
            string name = button.Current.Name;
            ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            Say("已点击“" + name + "”，正在检查包邮选项和温馨提示。");
            QueueFeedback(w);
        }
        catch (Exception ex) { FinishAttempt(w, "本次未能点击：" + ex.Message); }
    }

    bool PrepareBrowser(BrowserWindow browserWindow)
    {
        if (!IsWindowVisible(browserWindow.Handle)) return false;
        return BringBrowserForward(browserWindow.Handle);
    }

    bool BringBrowserForward(IntPtr handle)
    {
        if (IsIconic(handle)) ShowWindowAsync(handle, 9);
        for (int attempt = 0; attempt < 6; attempt++)
        {
            if (GetForegroundWindow() == handle && !IsIconic(handle)) return true;
            BringWindowToTop(handle);
            SetForegroundWindow(handle);
            Thread.Sleep(45);
        }
        return GetForegroundWindow() == handle && !IsIconic(handle);
    }

    void QueueFeedback(BrowserWindow w)
    {
        int id = runId;
        int delayMilliseconds = feedbackChecks < FastFeedbackChecks ? 150 : 700;
        Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delayMilliseconds);
                if (IsDisposed || !running || id != runId) return;
                ProcessFeedback(w, GetPageText(w), id);
            }
            catch (Exception ex)
            {
                if (running && id == runId)
                    FinishAttempt(w, "读取页面失败：" + ex.Message);
            }
        });
    }

    AutomationElement FindNamed(AutomationElement parent, ControlType type, string name)
    {
        return parent.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, type),
            new PropertyCondition(AutomationElement.NameProperty, name)));
    }

    AutomationElement FindNamedContaining(AutomationElement parent, string phrase)
    {
        var all = parent.FindAll(TreeScope.Descendants, Condition.TrueCondition);
        AutomationElement best = null;
        double bestArea = double.MaxValue;
        foreach (AutomationElement element in all)
        {
            try
            {
                string name = (element.Current.Name ?? "").Replace(" ", "").Replace("\r", "").Replace("\n", "");
                if (!name.Contains(phrase.Replace(" ", "")) || element.Current.IsOffscreen) continue;
                var bounds = element.Current.BoundingRectangle;
                if (bounds.IsEmpty || bounds.Width < 1 || bounds.Height < 1) continue;
                double area = bounds.Width * bounds.Height;
                if (area < bestArea) { best = element; bestArea = area; }
            }
            catch { }
        }
        return best;
    }

    bool ClickElement(AutomationElement element)
    {
        try
        {
            object invokeObject;
            if (element.TryGetCurrentPattern(InvokePattern.Pattern, out invokeObject))
            {
                ((InvokePattern)invokeObject).Invoke();
                return true;
            }
            object legacyObject;
            var legacyPattern = AutomationPattern.LookupById(10018);
            if (legacyPattern != null &&
                element.TryGetCurrentPattern(legacyPattern, out legacyObject))
            {
                var defaultAction = legacyObject.GetType().GetMethod("DoDefaultAction");
                if (defaultAction != null)
                {
                    defaultAction.Invoke(legacyObject, null);
                    return true;
                }
            }
            return false;
        }
        catch { return false; }
    }
    AutomationElement FindCheckboxBesideLabel(AutomationElement doc, AutomationElement label)
    {
        if (doc == null || label == null) return null;
        var labelRect = label.Current.BoundingRectangle;
        var checkboxes = doc.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox));
        AutomationElement nearest = null;
        double nearestDistance = double.MaxValue;
        foreach (AutomationElement candidate in checkboxes)
        {
            try
            {
                var rect = candidate.Current.BoundingRectangle;
                if (rect.IsEmpty || candidate.Current.IsOffscreen) continue;
                double centerY = rect.Top + rect.Height / 2;
                double labelCenterY = labelRect.Top + labelRect.Height / 2;
                if (Math.Abs(centerY - labelCenterY) > Math.Max(12, labelRect.Height)) continue;
                double horizontalGap = labelRect.Left - (rect.Left + rect.Width);
                if (horizontalGap < -4 || horizontalGap > 80) continue;
                double distance = Math.Abs(horizontalGap - 8) + Math.Abs(centerY - labelCenterY) * 2;
                if (distance < nearestDistance) { nearest = candidate; nearestDistance = distance; }
            }
            catch { }
        }
        return nearest;
    }

    bool EnsureChecked(AutomationElement checkbox, Func<AutomationElement> findAgain = null)
    {
        if (checkbox == null) return false;
        object pattern;
        if (!checkbox.TryGetCurrentPattern(TogglePattern.Pattern, out pattern)) return false;
        var toggle = (TogglePattern)pattern;
        if (toggle.Current.ToggleState == ToggleState.On)
        {
            Say("复选框已经勾选。");
            return true;
        }
        if (toggle.Current.ToggleState != ToggleState.Off) return false;

        toggle.Toggle();
        for (int attempt = 0; attempt < 8; attempt++)
        {
            try
            {
                var current = findAgain == null ? checkbox : findAgain();
                object currentPattern;
                if (current != null && current.TryGetCurrentPattern(TogglePattern.Pattern, out currentPattern) &&
                    ((TogglePattern)currentPattern).Current.ToggleState == ToggleState.On) return true;
            }
            catch (ElementNotAvailableException) { }
            Thread.Sleep(125);
        }
        return false;
    }

    void CheckFreeShipping(AutomationElement doc)
    {
        var boxes = doc.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox));
        var box = boxes.Cast<AutomationElement>().FirstOrDefault(element =>
            !element.Current.IsOffscreen && element.Current.Name.Contains("包邮"));
        if (box == null)
            box = FindCheckboxBesideLabel(doc, FindNamed(doc, ControlType.Text, "包邮"));
        if (box == null) return;
        if (!EnsureChecked(box))
            throw new InvalidOperationException("识别到包邮选项，但无法确认勾选状态。");
        Say("已确认包邮选项处于勾选状态。");
    }
    AutomationElement FindNoticeButton(AutomationElement doc)
    {
        if (doc == null) return null;
        return FindNamed(doc, ControlType.Button, "我已阅读并悉知") ??
               FindNamed(doc, ControlType.Button, "我已阅读并知悉");
    }

    AutomationElement FindNoticeCheckbox(AutomationElement doc)
    {
        if (doc == null) return null;
        const string text = "我已阅读并同意以上说明";
        var checkbox = FindNamed(doc, ControlType.CheckBox, text);
        if (checkbox != null && !checkbox.Current.IsOffscreen) return checkbox;
        return FindCheckboxBesideLabel(doc, FindNamedContaining(doc, text));
    }

    bool IsVisibleBrowserPoint(BrowserWindow window, Point point)
    {
        return GetForegroundWindow() == window.Handle &&
               GetAncestor(WindowFromPoint(point), 2) == window.Handle;
    }

    bool GetTopMostState()
    {
        if (!InvokeRequired) return TopMost;
        return (bool)Invoke(new Func<bool>(() => TopMost));
    }

    void SetTopMostState(bool value)
    {
        if (InvokeRequired) Invoke(new Action(() => TopMost = value));
        else TopMost = value;
    }

    bool EnsureVisibleNoticeChecked(BrowserWindow window)
    {
        bool wasTopMost = GetTopMostState();
        bool requestedMaximize = false;
        SetTopMostState(false);
        try
        {
            if (!BringBrowserForward(window.Handle)) return false;
            if (!IsZoomed(window.Handle))
            {
                requestedMaximize = ShowWindowAsync(window.Handle, 3);
                for (int attempt = 0; requestedMaximize && !IsZoomed(window.Handle) && attempt < 10; attempt++)
                    Thread.Sleep(30);
            }
            Thread.Sleep(180);
            var doc = GetDocument(window);
            if (doc == null) return false;
            ScrollControlIntoView(FindNamed(doc, ControlType.Text, "我已阅读并同意以上说明"));
            doc = GetDocument(window);
            if (doc == null) return false;
            return CheckNoticeByAppearance(window, doc);
        }
        finally
        {
            if (requestedMaximize) ShowWindowAsync(window.Handle, 9);
            SetTopMostState(wasTopMost);
        }
    }

    void ScrollControlIntoView(AutomationElement control)
    {
        object pattern;
        if (control != null && control.Current.IsOffscreen &&
            control.TryGetCurrentPattern(ScrollItemPattern.Pattern, out pattern))
            ((ScrollItemPattern)pattern).ScrollIntoView();
    }

    bool CheckNoticeByAppearance(BrowserWindow window, AutomationElement doc)
    {
        const string text = "我已阅读并同意以上说明";
        var label = FindNamed(doc, ControlType.Text, text);
        if (label == null || label.Current.IsOffscreen) return false;
        var bounds = label.Current.BoundingRectangle;
        if (bounds.IsEmpty || bounds.Height < 8 || bounds.Height > 55) return false;

        int y = (int)Math.Round(bounds.Top + bounds.Height / 2);
        int left = (int)bounds.Left - Math.Max(26, (int)Math.Ceiling(bounds.Height * 1.8));
        int width = (int)bounds.Left - left;
        if (!IsVisibleBrowserPoint(window, new Point(left, y)) ||
            !IsVisibleBrowserPoint(window, new Point(left + width - 1, y))) return false;
        using (var row = new Bitmap(width, 1))
        {
            using (var graphics = Graphics.FromImage(row))
                graphics.CopyFromScreen(left, y, 0, 0, row.Size);
            int bluePixels = 0;
            for (int x = 0; x < width; x++)
                if (IsCheckboxBlue(row.GetPixel(x, 0))) bluePixels++;
            if (bluePixels >= 7 && bluePixels <= 36) return true;

            var borders = new List<int>();
            for (int x = 0; x < width; x++)
            {
                Color color = row.GetPixel(x, 0);
                if (color.R >= 175 && color.R <= 240 && color.G > color.R &&
                    color.B >= color.G && color.B - color.R >= 5)
                    borders.Add(x);
            }
            if (borders.Count != 2 || borders[1] - borders[0] < 8 ||
                borders[1] - borders[0] > 36) return false;
            int center = (borders[0] + borders[1]) / 2;
            var point = new Point(left + center, y);
            if (!IsVisibleBrowserPoint(window, point)) return false;
            var previous = Cursor.Position;
            Cursor.Position = point;
            try
            {
                if (!IsVisibleBrowserPoint(window, point)) return false;
                mouse_event(0x0002 | 0x0004, 0, 0, 0, UIntPtr.Zero);
            }
            finally { Cursor.Position = previous; }
            for (int attempt = 0; attempt < 8; attempt++)
            {
                Thread.Sleep(125);
                if (!IsVisibleBrowserPoint(window, point)) return false;
                using (var graphics = Graphics.FromImage(row))
                    graphics.CopyFromScreen(left, y, 0, 0, row.Size);
                if (IsCheckboxBlue(row.GetPixel(borders[0] + 2, 0)) &&
                    IsCheckboxBlue(row.GetPixel(borders[1] - 2, 0))) return true;
            }
        }
        return false;
    }

    bool IsCheckboxBlue(Color color)
    {
        return color.R < 110 && color.G > color.R + 45 && color.B > color.G + 25;
    }

    bool HandleKnownTerms(BrowserWindow w, int id)
    {
        if (termsHandled || !running || id != runId) return false;
        var doc = GetDocument(w);
        var confirm = FindNoticeButton(doc);
        if (confirm == null) return false;
        if (!running || id != runId) return false;
        var checkbox = FindNoticeCheckbox(doc);
        object pattern;
        bool checkedNotice = checkbox != null && checkbox.TryGetCurrentPattern(TogglePattern.Pattern, out pattern)
            ? EnsureChecked(checkbox, () => FindNoticeCheckbox(GetDocument(w)))
            : EnsureVisibleNoticeChecked(w);
        if (!checkedNotice)
            throw new InvalidOperationException("无法确认温馨提示方框已勾选，流程停在说明弹窗。");
        Say("已确认“我已阅读并同意以上说明”处于勾选状态。");
        confirm = null;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            doc = GetDocument(w);
            confirm = FindNoticeButton(doc);
            ScrollControlIntoView(confirm);
            if (confirm != null && !confirm.Current.IsOffscreen && confirm.Current.IsEnabled) break;
            Thread.Sleep(125);
        }
        if (confirm == null || confirm.Current.IsOffscreen || !confirm.Current.IsEnabled)
            throw new Exception("“我已阅读并知悉”仍不可用。方框只点过一次，没有重复点。");
        if (!running || id != runId) return false;
        termsHandled = true;
        if (!ClickElement(confirm)) throw new Exception("无法点击“我已阅读并知悉”按钮。");
        Say("已点击蓝色知悉按钮，正在检查收货信息确认页。");
        return true;
    }

    string GetPageText(BrowserWindow w)
    {
        var doc = GetDocument(w); if (doc == null) return "";
        var elements = doc.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
        var text = new StringBuilder();
        foreach (AutomationElement el in elements) try { text.Append(el.Current.Name).Append(" "); } catch { }
        return text.ToString();
    }

    void ProcessFeedback(BrowserWindow w, string text, int id)
    {
        if (!running || id != runId) return;
        var capacityReason = new[] { "今日接单数量已满", "接单数量已满", "今日已满", "名额已满", "人数已满", "名额已抢完" }
            .FirstOrDefault(reason => string.Concat(text.Where(c => !char.IsWhiteSpace(c))).Contains(reason));
        if (capacityReason != null)
        {
            if (!running || id != runId) return;
            CloseCapacityNotice(w, capacityReason);
            string result = capacityReason.StartsWith("今日") || capacityReason == "接单数量已满"
                ? "今日数量已满，抢单失败" : capacityReason;
            FinishAttempt(w, result, true, "本次已结束。");
            return;
        }
        if (orderSubmitHandled && (text.Contains("支付方式") || text.Contains("微信支付") ||
            text.Contains("支付宝") || text.Contains("付款二维码") || text.Contains("扫码支付")))
        {
            ShowOrderNotice(w, "请手动付款", true);
            FinishAttempt(w, "抢单成功，请手动付款。", false);
            return;
        }
        if (text.Contains("验证码") || text.Contains("安全验证"))
        {
            FinishAttempt(w, "页面要求验证码或安全验证，本轮结束。");
            return;
        }
        var doc = GetDocument(w);
        if (!termsHandled && doc != null) CheckFreeShipping(doc);
        if (!running || id != runId) return;
        if (HandleKnownTerms(w, id)) { feedbackChecks = 0; QueueFeedback(w); return; }
        if (!running || id != runId) return;
        if (TryContinueOrderStep(w, id)) return;
        if (++feedbackChecks < MaxFeedbackChecks) { QueueFeedback(w); return; }
        string[] quoteSteps = { "打开收货地址编辑", "选择默认收货地址", "打开联系方式编辑",
            "选择默认联系人", "提交询价" };
        string pendingStep = !termsHandled ? "等待温馨提示" :
            orderSubmitHandled ? "等待提交询价结果" : quoteSteps[quoteSelectionSteps];
        FinishAttempt(w, "等待超时，当前步骤：" + pendingStep + "。");
    }

    bool TryContinueOrderStep(BrowserWindow w, int id)
    {
        if (!termsHandled || orderSubmitHandled || !running || id != runId) return false;
        var doc = GetDocument(w);
        if (doc == null) return false;
        var quoteButton = FindNamed(doc, ControlType.Button, "提交询价");
        return (quoteButton != null || quoteSelectionSteps > 0) &&
            ContinueQuote(w, doc, quoteButton, id);
    }

    bool ContinueQuote(BrowserWindow window, AutomationElement doc, AutomationElement submit, int id)
    {
        var controls = doc.FindAll(TreeScope.Descendants, Condition.TrueCondition)
            .Cast<AutomationElement>().Where(e => !e.Current.IsOffscreen).ToList();
        var names = new HashSet<string>(controls.Select(e => (e.Current.Name ?? "").Trim()));
        bool contactDialog = names.Contains("选择下单/技术联系人");
        bool addressDialog = names.Contains("选择收货地址") || names.Contains("选择地址");
        AutomationElement action;
        string description;
        if (quoteSelectionSteps == 1 || quoteSelectionSteps == 3)
        {
            bool selectingAddress = quoteSelectionSteps == 1;
            if (selectingAddress ? !addressDialog : !contactDialog) return false;
            var defaults = controls.Where(e => e.Current.Name == "默认地址" ||
                (!selectingAddress && e.Current.Name == "默认联系人")).ToList();
            var matches = controls.Where(e => e.Current.Name == "使用" && e.Current.IsEnabled &&
                defaults.Any(marker => SameQuoteRow(marker, e, false))).ToList();
            if (matches.Count != 1)
                throw new InvalidOperationException("无法唯一识别默认" + (selectingAddress ? "收货地址" : "联系人") + "对应的「使用」按钮。");
            action = matches[0];
            description = selectingAddress ? "已选择默认收货地址。" : "已选择默认联系人。";
        }
        else
        {
            if (contactDialog || addressDialog || submit == null || submit.Current.IsOffscreen) return false;
            if (quoteSelectionSteps < 4)
            {
                string field = quoteSelectionSteps == 0 ? "收货地址" : "联系方式";
                var label = controls.FirstOrDefault(e => e.Current.Name == field);
                var edits = controls.Where(e => e.Current.Name == "编辑" && e.Current.IsEnabled &&
                    label != null && SameQuoteRow(label, e, true)).ToList();
                if (edits.Count != 1) return false;
                action = edits[0];
                description = "已打开「" + field + "」编辑。";
            }
            else
            {
                if (names.Contains("无商品信息") || names.Contains("系统异常"))
                    throw new InvalidOperationException("询价页没有商品或显示系统异常，无法提交。");
                if (names.Contains("请添加收货地址") || names.Contains("请先添加联系人") ||
                    names.Contains("请添加发票信息") || names.Contains("请先选择收货地址") ||
                    !submit.Current.IsEnabled) return false;
                action = submit;
                description = "正在点击最后一步「提交询价」。";
            }
        }
        if (!running || id != runId) return false;
        if (!ClickElement(action))
            throw new InvalidOperationException("无法操作询价页控件：" + action.Current.Name +
                "（页面未提供可用的标准点击或默认操作）。");
        if (quoteSelectionSteps == 4)
        {
            orderSubmitHandled = true;
            description = "已点击最后一步「提交询价」，正在检查提交结果。";
        }
        else quoteSelectionSteps++;
        Say(description);
        feedbackChecks = 0;
        QueueFeedback(window);
        return true;
    }

    bool SameQuoteRow(AutomationElement label, AutomationElement action, bool actionOnRight)
    {
        var row = label.Current.BoundingRectangle;
        var bounds = action.Current.BoundingRectangle;
        return !row.IsEmpty && !bounds.IsEmpty && bounds.Top < row.Bottom &&
               bounds.Bottom > row.Top && (!actionOnRight || bounds.Left > row.Right);
    }

    void ShowOrderNotice(BrowserWindow window, string detail, bool succeeded = false)
    {
        string title = batchTime.ToString("yyyy年M月d日") +
            (batchTime.Hour < 12 ? " 上午" : " 下午") + (succeeded ? "抢单成功" : "抢单失败");
        var notice = new OrderNotice
        {
            Text = title,
            ClientSize = new Size(390, 170),
            StartPosition = FormStartPosition.Manual,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            Font = Font
        };
        var area = Screen.FromControl(this).WorkingArea;
        var ownerBounds = WindowState == FormWindowState.Minimized ? RestoreBounds : Bounds;
        notice.Location = new Point(
            Math.Max(area.Left, Math.Min(area.Right - notice.Width, ownerBounds.Left + (ownerBounds.Width - notice.Width) / 2)),
            Math.Max(area.Top, Math.Min(area.Bottom - notice.Height, ownerBounds.Top + (ownerBounds.Height - notice.Height) / 2)));
        var message = new Label
        {
            Text = title + Environment.NewLine + window.Process + Environment.NewLine +
                (succeeded ? detail : "原因：" + detail),
            Dock = DockStyle.Fill,
            Padding = new Padding(16)
        };
        var close = new Button { Text = "关闭", Dock = DockStyle.Bottom, Height = 36 };
        close.Click += (sender, args) => notice.Close();
        notice.Controls.Add(message);
        notice.Controls.Add(close);
        notice.Show(this);
    }

    void CloseCapacityNotice(BrowserWindow window, string reason)
    {
        try
        {
            var doc = GetDocument(window);
            if (doc == null) return;
            var text = FindNamedContaining(doc, reason);
            if (text == null) return;
            var parent = TreeWalker.ControlViewWalker.GetParent(text);
            for (int depth = 0; depth < 10 && parent != null && !parent.Equals(doc); depth++)
            {
                var bounds = parent.Current.BoundingRectangle;
                if (bounds.IsEmpty || bounds.Width > 1400 || bounds.Height > 1000)
                {
                    parent = TreeWalker.ControlViewWalker.GetParent(parent);
                    continue;
                }
                var close = parent.FindAll(TreeScope.Descendants, Condition.TrueCondition)
                    .Cast<AutomationElement>().Where(element =>
                    {
                        var name = (element.Current.Name ?? "").Trim();
                        var location = element.Current.BoundingRectangle;
                        return !element.Current.IsOffscreen && element.Current.IsEnabled &&
                            !location.IsEmpty && bounds.Contains(location) &&
                            location.Width <= 64 && location.Height <= 64 &&
                            bounds.Right - location.Right <= 64 && location.Top - bounds.Top <= 64 &&
                            (name == "关闭" || name == "关闭提示" || name == "关闭弹窗" ||
                             name == "×" || name == "✕" || name == "✖" ||
                             string.Equals(name, "Close", StringComparison.OrdinalIgnoreCase));
                    }).ToList();
                if (close.Count > 0)
                {
                    var actionable = close.Where(element =>
                    {
                        object pattern;
                        return element.TryGetCurrentPattern(InvokePattern.Pattern, out pattern);
                    }).ToList();
                    if ((actionable.Count == 1 && ClickElement(actionable[0])) ||
                        (actionable.Count == 0 && close.Count == 1 && ClickNoticeClosePoint(window, close[0])))
                    {
                        for (int attempt = 0; attempt < 6; attempt++)
                        {
                            var current = GetDocument(window);
                            if (current != null && FindNamedContaining(current, reason) == null)
                            {
                                Say("已关闭网页上的数量已满提示。");
                                return;
                            }
                            Thread.Sleep(100);
                        }
                        Say("已触发关闭，但网页提示仍可见。");
                        return;
                    }
                    break;
                }
                parent = TreeWalker.ControlViewWalker.GetParent(parent);
            }
            Say("未识别到「" + reason + "」提示内的关闭按钮。");
        }
        catch (Exception ex) { Say("关闭接单提示失败：" + ex.Message); }
    }

    bool ClickNoticeClosePoint(BrowserWindow window, AutomationElement close)
    {
        if (!BringBrowserForward(window.Handle)) return false;
        System.Windows.Point clickable;
        if (!close.TryGetClickablePoint(out clickable)) return false;
        var hit = AutomationElement.FromPoint(clickable);
        if (hit == null || !hit.Equals(close)) return false;
        var point = new Point((int)clickable.X, (int)clickable.Y);
        if (!IsVisibleBrowserPoint(window, point)) return false;
        var previous = Cursor.Position;
        try
        {
            Cursor.Position = point;
            if (!IsVisibleBrowserPoint(window, point)) return false;
            mouse_event(0x0002 | 0x0004, 0, 0, 0, UIntPtr.Zero);
            return true;
        }
        finally { Cursor.Position = previous; }
    }

    void FinishAttempt(BrowserWindow window, string result, bool showFailure = true, string summary = null)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(() => FinishAttempt(window, result, showFailure, summary))); }
            catch (InvalidOperationException) { }
            return;
        }
        Say("[" + window.Process + "] " + (summary ?? "") + result);
        if (showFailure) ShowOrderNotice(window, result);
        if (pendingWindows.Count > 0)
        {
            var next = pendingWindows.Dequeue();
            int id = runId;
            BeginInvoke(new Action(() => { if (running && id == runId) AttemptOnce(next, true); }));
            return;
        }
        if (!scheduledRun)
        {
            StopWaiting();
            return;
        }

        var now = DateTime.Now;
        if (target <= now) target = NextScheduledTime(now);
        testFlowButton.Enabled = true;
        Say(result + " 下一轮：" + target.ToString("yyyy-MM-dd HH:mm:ss") + "。");
        QueueBatchAttempt(scheduledWindows, target);
    }

    void StopWaiting()
    {
        if (cts != null) { cts.Cancel(); cts.Dispose(); cts = null; }
        runId++;
        scheduledRun = false;
        scheduledWindows = null;
        pendingWindows.Clear();
        mode.Enabled = true; customTime.Enabled = customMode.Checked;
        running = false; start.Enabled = true; testFlowButton.Enabled = true; stop.Enabled = false; countdown.Text = "已停止";
    }

    void UpdateCountdown()
    {
        if (!running) { if (countdown.Text != "已停止") countdown.Text = "未启动"; return; }
        var remaining = target - DateTime.Now;
        if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
        countdown.Text = string.Format("{0:00}:{1:00}:{2:00}", (int)remaining.TotalHours, remaining.Minutes, remaining.Seconds);
    }

    protected override void OnFormClosing(FormClosingEventArgs e) { StopWaiting(); base.OnFormClosing(e); }
}



