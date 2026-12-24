using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Diagnostics;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using System.Drawing.Drawing2D;
using System.Text;

partial class Meter : Form
{
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")]
    static extern bool ReleaseCapture();
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr h, int m, int w, int l);
    static bool zh = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
    static string home = Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
    static string exe;
    string id = Guid.Empty.ToString(), status = (zh ? "正在读取本地统计…" : "Reading local totals…");
    public class Detail
    {
        public long inputTokens, cacheReadTokens, outputTokens;
        public string tier;
        public Detail[] tierBreakdowns;
    }

    static double[] Rates(string name)
    {
        switch (name.ToLowerInvariant())
        {
            case "gpt-6.3-astra":
            case "gpt-6.2-astra":
                return new double[]
                {
                    200,
                    10,
                    1000
                };
            case "gpt-6.2-sol":
            case "gpt-6.1-sol":
                return new double[]
                {
                    50,
                    2.5,
                    250
                };
            case "gpt-6.1-terra":
                return new double[]
                {
                    25,
                    1.25,
                    125
                };
            case "gpt-6-astra":
                return new double[]
                {
                    250,
                    25,
                    1250
                };
            case "gpt-6-sol":
                return new double[]
                {
                    50,
                    5,
                    250
                };
            case "gpt-6-luna":
                return new double[]
                {
                    2.5,
                    .25,
                    12.5
                };
            case "gpt-5.6-sol":
                return new double[]
                {
                    125,
                    12.5,
                    750
                };
            case "gpt-5.6-terra":
                return new double[]
                {
                    50,
                    5,
                    300
                };
            case "gpt-5.6-luna":
                return new double[]
                {
                    5,
                    .5,
                    30
                };
            case "gpt-5.3-codex":
            case "gpt-5.2":
                return new double[]
                {
                    43.75,
                    4.375,
                    350
                };
            default:
                return null;
        }
    }

    static void Allocate(Row[] all, Period p)
    {
        if (p == null || p.reset <= DateTime.Now)
            return;
        DateTime start = p.reset.ToUniversalTime().AddDays(-7);
        // ccusage accepts dates only. Use the closest local midnight to the reset instant.
        int offset = (int)Math.Round((start.Date - start).TotalHours);
        DateTime date = start.Date;
        if (offset < -12)
        {
            offset += 24;
            date = date.AddDays(1);
        }

        string zone = "Etc/GMT" + (offset > 0 ? "-" : "+") + Math.Abs(offset);
        if (Math.Abs((start - start.Date).TotalHours - 3.5) < .25 && TimeZoneInfo.FindSystemTimeZoneById("Newfoundland Standard Time").GetUtcOffset(start).TotalHours == -3.5)
            zone = "America/St_Johns";
        var data = Read("session --since " + date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + " --timezone " + zone).sessions;
        var weights = new Dictionary<string, double>();
        double total = 0;
        foreach (var r in data)
        {
            double w = 0;
            foreach (var kv in r.models)
            {
                var rate = Rates(kv.Key);
                if (rate == null)
                    return;
                var m = kv.Value;
                foreach (var t in m.tierBreakdowns != null && m.tierBreakdowns.Length > 0 ? m.tierBreakdowns : new[]
                {
                    m
                }

                )
                {
                    double f = t.tier == "fast" || t.tier == "priority" ? 2 : 1;
                    w += f * (rate[0] * t.inputTokens + rate[1] * t.cacheReadTokens + rate[2] * t.outputTokens);
                }
            }

            double previous;
            weights.TryGetValue(r.key, out previous);
            weights[r.key] = previous + w;
            total += w;
        }

        if (total <= 0)
            return;
        foreach (var r in all)
        {
            double w;
            weights.TryGetValue(r.key, out w);
            r.percent = p.used_percent * w / total;
            r.usd = p.monthly > 0 ? Amount(p.monthly, r.percent) : -1;
        }
    }

    public class Row
    {
        public Dictionary<string, Detail> models;
        public double usd = -1, percent = -1;
        public string price
        {
            get
            {
                return usd < 0 ? "—" : usd > 0 && usd < .01 ? "<$0.01" : "$" + usd.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        public string share
        {
            get
            {
                return percent < 0 ? "—" : percent > 0 && percent < .01 ? "<0.01%" : percent.ToString("F2") + "%";
            }
        }

        public string sessionId, lastActivity, date;
        public long totalTokens, inputTokens, cacheReadTokens, outputTokens;
        public string key
        {
            get
            {
                return KeyFor(sessionId);
            }
        }

        public string title = "";
        public override string ToString()
        {
            return DateTimeOffset.Parse(lastActivity).LocalDateTime.ToString("MM/dd HH:mm") + "   " + key.Substring(0, 8) + "   " + title + "   " + totalTokens.ToString("N0");
        }
    }

    public class Report
    {
        public Row[] daily, sessions;
    }

    Row[] rows = new Row[0];
    Row day, sel;
    bool busy, mini, fail;
    float scale;
    System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    static Report Read(string command)
    {
        var info = new ProcessStartInfo(exe, "codex " + command + " --offline --no-cost --json")
        {
            WorkingDirectory = Path.GetDirectoryName(exe),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        using (var p = Process.Start(info))
        {
            var t = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(20000))
            {
                p.Kill();
                throw new Exception((zh ? "读取超时" : "Read timed out"));
            }

            if (p.ExitCode != 0)
                throw new Exception((zh ? "统计命令失败" : "Report failed"));
            return new JavaScriptSerializer
            {
                MaxJsonLength = int.MaxValue
            }.Deserialize<Report>(t.Result);
        }
    }

    static Row[] Sessions()
    {
        var list = MergeSegments(Read("session").sessions);
        try
        {
            var names = new Dictionary<string, string>();
            var parser = new JavaScriptSerializer();
            foreach (var line in File.ReadLines(Path.Combine(home, "session_index.jsonl")))
            {
                try
                {
                    var a = parser.Deserialize<Dictionary<string, object>>(line);
                    names[(string)a["id"]] = (string)a["thread_name"];
                }
                catch
                {
                }
            }

            foreach (var r in list)
                if (names.ContainsKey(r.key))
                    r.title = names[r.key] ?? "";
        }
        catch
        {
        }

        return list;
    }

    static Row Today()
    {
        string d = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return Read("daily --since " + d + " --until " + d + "").daily.FirstOrDefault(x => x.date == d) ?? new Row();
    }

    public class Envelope
    {
        public string timestamp;
        public Payload payload;
    }

    public class Payload
    {
        public Limits rate_limits;
    }

    public class Limits
    {
        public string limit_id, plan_type;
        public Period primary, secondary;
    }

    public class Period
    {
        public string plan;
        public int monthly { get { return selectedPlan != 0 ? selectedPlan :
            plan == "prolite" ? 100 : plan == "plus" ? 20 : plan == "pro" ? 200 : 0; } }
        public int window_minutes;
        public double used_percent;
        public long resets_at;
        public DateTime stamp, reset;
        public string Money
        {
            get
            {
                if (monthly == 0)
                    return "—";
                return Dollars(Amount(monthly, used_percent));
            }
        }
    }

    Period week;
    static Period Latest()
    {
        Period best = null;
        try
        {
            var j = new JavaScriptSerializer
            {
                MaxJsonLength = 1048576
            };
            foreach (var file in new DirectoryInfo(Path.Combine(home, "sessions")).EnumerateFiles("*.jsonl", SearchOption.AllDirectories).OrderByDescending(x => x.LastWriteTimeUtc).Take(12))
            {
                try
                {
                    string data;
                    using (var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        stream.Position = Math.Max(0L, stream.Length - 262144L);
                        using (var reader = new StreamReader(stream))
                            data = reader.ReadToEnd();
                    }

                    foreach (string line in data.Split('\n').Reverse())
                    {
                        if (!line.Contains("\"rate_limits\":{") || !line.Contains("\"token_count\""))
                            continue;
                        Envelope e;
                        try
                        {
                            e = j.Deserialize<Envelope>(line);
                        }
                        catch
                        {
                            continue;
                        }

                        if (e == null || e.payload == null)
                            continue;
                        var lim = e.payload.rate_limits;
                        if (lim == null || lim.limit_id != "codex")
                            continue;
                        var p = new[]
                        {
                            lim.primary,
                            lim.secondary
                        }.FirstOrDefault(x => x != null && x.window_minutes == 10080);
                        if (p == null || p.used_percent < 0 || p.used_percent > 100)
                            continue;
                        p.plan = lim.plan_type;
                        p.reset = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(p.resets_at).ToLocalTime();
                        p.stamp = DateTimeOffset.Parse(e.timestamp).LocalDateTime;
                        if (p.reset > DateTime.Now && (best == null || p.stamp > best.stamp))
                            best = p;
                        break;
                    }
                }
                catch
                {
                }
            }
        }
        catch
        {
        }

        return best;
    }

    void DrawQuota(Graphics g)
    {
        using (var b = new SolidBrush(Color.FromArgb(34, 42, 56)))
            g.FillRectangle(b, 0, S(298), Width, S(112));
        T(g, PlanName(week == null ? selectedPlan : week.monthly) + (zh ? "  ▾   折算" : "  ▾   Estimate"), 16, 346, 174, 12, green, true);
        if (week == null || week.reset <= DateTime.Now)
        {
            T(g, (zh ? "账号周额度  ·  等待最新用量记录" : "Waiting for weekly usage data"), 16, 332, 305, 14, muted);
            return;
        }

        double used = week.used_percent;
        T(g, (zh ? "账号周用量  " : "Week used  ") + used.ToString("0.#") + "%", 16, 304, 172, 15, white, true);
        T(g, (zh ? "剩余 " : "Left ") + (100 - used).ToString("0.#") + "%", 188, 304, 133, 14, green, true, true);
        using (var b = new SolidBrush(Color.FromArgb(62, 74, 93)))
            g.FillRectangle(b, S(17), S(334), S(304), S(4));
        using (var b = new SolidBrush(ColorTranslator.FromHtml(used >= 85 ? "#FFA68A" : green)))
            g.FillRectangle(b, S(17), S(334), S((float)(304 * used / 100)), S(4));
        
        T(g, week.monthly > 0 ? week.Money + " / " + Dollars(Amount(week.monthly, 100)) : "—", 196, 344, 125, 14, white, true, true);
        T(g, (zh ? "记录 " : "As of ") + week.stamp.ToString("MM/dd HH:mm"), 16, 376, 152, 12, muted);
        T(g, week.reset.ToString("MM/dd HH:mm") + (zh ? " 重置" : " reset"), 165, 376, 156, 12, muted, false, true);
    }

    void UpdateData()
    {
        if (busy)
            return;
        busy = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            Row[] all = null;
            Row daily = null;
            string err = null;
            var latest = Latest();
            try
            {
                all = Sessions();
                daily = Today();
                try
                {
                    Allocate(all, latest);
                }
                catch
                {
                }
            }
            catch (Exception e)
            {
                err = e is System.ComponentModel.Win32Exception ? (zh ? "找不到 ccusage" : "Missing ccusage") : (zh ? "读取失败" : "Read failed");
            }

            try
            {
                BeginInvoke((Action)delegate
                {
                    week = latest;
                    busy = false;
                    fail = err != null;
                    if (!fail)
                    {
                        rows = all;
                        Reprice();
                        day = daily;
                        MatchTitle();
                        lastData = DateTime.UtcNow;
                        Text = (zh ? "Token 观察窗 · " : "Thread Meter · ") + (week == null ? "—" : week.used_percent + "% " + week.Money) + " · " + id.Substring(0, 8) + " " + (sel == null ? "—" : sel.price) + " · " + DateTime.Now.ToString("HH:mm:ss");
                        status = DateTime.Now.ToString("HH:mm:ss") + (zh ? " 更新  ·  每 5 秒" : "   ·   every 5 s");
                    }
                    else
                        status = err + (zh ? "  ·  数据未更新，自动重试" : "  ·  stale, retrying");
                    Invalidate();
                });
            }
            catch (InvalidOperationException)
            {
            }
        });
    }

    int S(float n)
    {
        return (int)Math.Round(n * scale);
    }

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr hwnd, StringBuilder name, int len);
    [StructLayout(LayoutKind.Sequential)]
    struct RECT
    {
        public int left, top, right, bottom;
    }

    readonly System.Windows.Forms.Timer tracker = new System.Windows.Forms.Timer();
    IntPtr host = IntPtr.Zero, checkedWindow = IntPtr.Zero;
    bool isHost, reading, manual, dragging, dialog;
    string activeTitle = "", hint = (zh ? "正在识别会话" : "Matching thread…");
    int rightGap, topGap;
    DateTime nextRead, raiseAt, lastData;
    protected override bool ShowWithoutActivation
    {
        get
        {
            return true;
        }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80 | 0x08000000;
            return cp;
        }
    }

    static EventWaitHandle showRequest;
    bool standalone;
    NotifyIcon tray;
    void Recall()
    {
        if (dialog && picker != null) { picker.Activate(); return; }
        mini = false;
        Fit();
        rightGap = S(22);
        topGap = S(82);
        standalone = true;
        host = checkedWindow = IntPtr.Zero;
        isHost = false;
        activeTitle = "";
        manual = false;
        MatchTitle();
        nextRead = raiseAt = DateTime.MinValue;
        var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(Math.Max(screen.Left,screen.Right-Width-rightGap),
            Math.Max(screen.Top, Math.Min(screen.Top+topGap, screen.Bottom-Height)));
        Show();
        SetWindowPos(Handle, new IntPtr(-1), Left, Top, 0, 0, 0x0051);
        Invalidate();
        Follow();
        UpdateData();
    }

    void SetupTray()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(zh ? "显示悬浮窗" : "Show meter", null, delegate { Recall(); });
        menu.Items.Add(zh ? "退出" : "Exit", null, delegate { Close(); });
        tray = new NotifyIcon { Icon = SystemIcons.Information, Text = "Codex Thread Meter", ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += delegate { Recall(); };
        FormClosed += delegate { tray.Visible = false; tray.Dispose(); menu.Dispose(); };
    }
    static bool ChatWindow(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero)
            return false;
        try
        {
            int pid;
            GetWindowThreadProcessId(ptr, out pid);
            using (var p = Process.GetProcessById(pid))
            {
                if (!p.ProcessName.Equals("ChatGPT", StringComparison.OrdinalIgnoreCase) && !p.ProcessName.Equals("Codex", StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            var n = new StringBuilder(128);
            GetClassName(ptr, n, 128);
            return n.ToString() == "Chrome_WidgetWin_1";
        }
        catch
        {
            return false;
        }
    }

    static string DocTitle(IntPtr ptr)
    {
        var root = System.Windows.Automation.AutomationElement.FromHandle(ptr);
        var doc = root.FindFirst(System.Windows.Automation.TreeScope.Descendants, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Document));
        return doc == null ? null : doc.Current.Name;
    }

    static string Clean(string t)
    {
        return System.Text.RegularExpressions.Regex.Replace(t ?? "", @"\s+", " ").Trim();
    }

    void MatchTitle()
    {
        if (manual)
        {
            sel = rows.FirstOrDefault(x => x.key == id);
            return;
        }

        var matches = activeTitle.Length == 0 ? new Row[0] : rows.Where(x => String.Equals(Clean(x.title), activeTitle, StringComparison.OrdinalIgnoreCase)).ToArray();
        sel = matches.Length == 1 ? matches[0] : null;
        hint = matches.Length > 1 ? (zh ? "标题重复，请点切换" : "Duplicate title · select a thread") : rows.Length == 0 ? (zh ? "正在加载统计" : "Loading usage…") : activeTitle.Length == 0 ? (zh ? "正在识别会话" : "Matching thread…") : (zh ? "未匹配到本地会话" : "No matching local thread");
        id = sel == null ? Guid.Empty.ToString() : sel.key;
    }

    void ApplyTitle(string t)
    {
        t = Clean(t);
        if (activeTitle == t)
            return;
        activeTitle = t;
        manual = false;
        MatchTitle();
        Invalidate();
    }

    void PollDoc()
    {
        if (reading || DateTime.UtcNow < nextRead)
            return;
        reading = true;
        nextRead = DateTime.UtcNow.AddMilliseconds(550);
        var h = host;
        ThreadPool.QueueUserWorkItem(delegate
        {
            string t = null;
            try
            {
                t = DocTitle(h);
            }
            catch
            {
            }

            try
            {
                BeginInvoke((Action)delegate
                {
                    reading = false;
                    if (h == host && !dialog)
                        ApplyTitle(t);
                });
            }
            catch (InvalidOperationException)
            {
            }
        });
    }

    void Follow()
    {
        if (dragging)
            return;
        var front = GetForegroundWindow();
        if (front != checkedWindow)
        {
            checkedWindow = front;
            isHost = ChatWindow(front);
            raiseAt = DateTime.MinValue;
        }

        if (standalone && !isHost) return;
        if (isHost && front != host)
        {
            standalone = false;
            host = front;
            activeTitle = "";
            manual = false;
            MatchTitle();
            nextRead = DateTime.MinValue;
        }

        RECT r;
        if (host == IntPtr.Zero || !IsWindowVisible(host) || IsIconic(host) || !GetWindowRect(host, out r))
        {
            if (Visible)
                Hide();
            if (dialog && picker != null)
                picker.Close();
            return;
        }

        if (dialog)
            return;
        if (!isHost && front != Handle)
        {
            if (Visible)
                Hide();
            return;
        }

        var a = Rectangle.Intersect(Screen.FromHandle(host).WorkingArea, Rectangle.FromLTRB(r.left, r.top, r.right, r.bottom));
        if (a.Width < 240 || a.Height < 100)
        {
            if (Visible)
                Hide();
            return;
        }

        int x = Math.Max(a.Left, Math.Min(a.Right - Width, a.Right - Width - rightGap)), y = Math.Max(a.Top, Math.Min(a.Bottom - Height, a.Top + topGap));
        if (!Visible)
        {
            manual = false;
            activeTitle = "";
            MatchTitle();
            Invalidate();
            Location = new Point(x, y);
            Show();
            nextRead = DateTime.MinValue;
            raiseAt = DateTime.MinValue;
            if (DateTime.UtcNow > lastData.AddSeconds(4))
                UpdateData();
        }

        if (Left != x || Top != y || DateTime.UtcNow >= raiseAt)
        {
            SetWindowPos(Handle, new IntPtr(-1), x, y, 0, 0, 0x0011);
            raiseAt = DateTime.UtcNow.AddMilliseconds(700);
        }

        PollDoc();
    }

    Form picker;
    void Remember()
    {
        RECT r;
        if (GetWindowRect(host, out r))
        {
            var a = Rectangle.Intersect(Screen.FromHandle(host).WorkingArea, Rectangle.FromLTRB(r.left, r.top, r.right, r.bottom));
            rightGap = Math.Max(0, a.Right - Right);
            topGap = Math.Max(0, Top - a.Top);
        }
    }

    void Fit()
    {
        ClientSize = new Size(S(338), S(mini ? 48 : 443));
        var a = Screen.FromControl(this).WorkingArea;
        Left = Math.Max(a.Left, Math.Min(a.Right - Width, Left));
        Top = Math.Max(a.Top, Math.Min(a.Bottom - Height, Top));
        using (var path = new GraphicsPath())
        {
            int d = S(26);
            path.AddArc(0, 0, d, d, 180, 90);
            path.AddArc(Width - d, 0, d, d, 270, 90);
            path.AddArc(Width - d, Height - d, d, d, 0, 90);
            path.AddArc(0, Height - d, d, d, 90, 90);
            path.CloseFigure();
            Region = new Region(path);
        }

        Invalidate();
    }

    Meter()
    {
        Text = (zh ? "Token 观察窗" : "Thread Meter");
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(24, 29, 40);
        StartPosition = FormStartPosition.Manual;
        using (var g = CreateGraphics())
            scale = g.DpiX / 96f;
        var a = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(a.Right - S(362), a.Top + S(92));
        Fit();
        rightGap = S(22);
        topGap = S(82);
        Shown += delegate
        {
            tracker.Interval = 130;
            tracker.Tick += delegate
            {
                if (showRequest.WaitOne(0)) { Recall(); shownAck.Set(); } else Follow();
            };
            tracker.Start();
            timer.Interval = 5000;
            timer.Tick += delegate
            {
                if (Visible || dialog)
                    UpdateData();
            };
            timer.Start();
            SetupTray();
            Recall();
        };
    }

    const string white = "#F0F4FA", muted = "#A9B6CA", green = "#63E3C0", blue = "#94B8FF";
    void T(Graphics g, string s, int x, int y, int w, int size, string color, bool bold = false, bool right = false)
    {
        using (var f = new Font(zh ? "Microsoft YaHei UI" : "Segoe UI", S(size), bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            TextRenderer.DrawText(g, s, f, new Rectangle(S(x), S(y), S(w), S(size + 10)), ColorTranslator.FromHtml(color), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | (right ? TextFormatFlags.Right : 0));
    }

    string N(Row r, Func<Row, long> get)
    {
        return r == null ? "—" : get(r).ToString("N0");
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        string total = N(sel, r => r.totalTokens);
        T(g, mini ? (sel == null ? (zh ? "等待匹配" : "Matching…") : (zh ? "会话  " : "Chat  ") + id.Substring(30)) : (zh ? "Codex   /   Token 用量" : "Codex   /   Thread Meter"), 16, 11, mini ? 126 : 235, 14, mini ? muted : white, true);
        if (mini)
            T(g, fail ? (zh ? "更新失败" : "Refresh failed") : sel == null ? "—" : (zh ? "周估 " : "Est. ") + sel.price, 139, 10, 118, 15, green, true, true);
        T(g, mini ? "＋" : "−", 269, 7, 26, 20, muted);
        T(g, "×", 305, 7, 24, 20, muted);
        if (mini)
            return;
        using (var brush = new SolidBrush(Color.FromArgb(34, 42, 56)))
            g.FillRectangle(brush, 0, S(46), Width, S(70));
        T(g, sel == null ? (standalone ? (zh ? "切回 ChatGPT 或选择会话" : "Focus ChatGPT or pick a chat") : hint) : (manual ? (zh ? "手动  " : "Manual  ") : (zh ? "跟随  " : "Auto  ")) + id.Substring(30) + "   " + sel.title, 16, 50, 234, 12, muted);
        T(g, (zh ? "切换 ▾" : "Chats ▾"), 253, 49, 68, 13, green, true, true);
        T(g, total, 15, 72, 305, 23, green, true);
        T(g, (zh ? "会话明细" : "This thread"), 16, 125, 112, 12, muted);
        T(g, "Token", 200, 125, 121, 12, muted, false, true);
        string[] labels =
        {
            (zh ? "未缓存输入" : "Fresh input"),
            (zh ? "缓存读取" : "Cache read"),
            (zh ? "输出（含推理）" : "Output incl. reasoning"),
            (zh ? "今日全部会话" : "Today, all threads")
        };
        string[] vals =
        {
            N(sel, r => r.inputTokens),
            N(sel, r => r.cacheReadTokens),
            N(sel, r => r.outputTokens),
            N(day, r => r.totalTokens)
        };
        for (int i = 0; i < 4; i++)
        {
            int y = 149 + i * 25 + (i == 3 ? 6 : 0);
            T(g, labels[i], 16, y, 140, 13, i == 3 ? blue : white, i == 3);
            T(g, vals[i], 150, y, 171, 14, i == 3 ? blue : white, true, true);
        }

        using (var pen = new Pen(Color.FromArgb(55, 65, 82)))
            g.DrawLine(pen, S(16), S(225), S(322), S(225));
        T(g, (zh ? "本会话周估算" : "Week estimate"), 16, 263, 122, 13, green, true);
        T(g, sel == null ? "—" : sel.share + "   ·   " + sel.price, 133, 261, 188, 15, green, true, true);
        DrawQuota(g);
        T(g, status, 16, 416, 230, 12, fail ? "#FFA68A" : muted);
        T(g, (zh ? "立即刷新" : "Refresh"), 236, 416, 85, 12, green, false, true);
    }

    void Choose()
    {
        using (var f = new Form())
        {
            picker = f;
            f.Text = (zh ? "会话费用  ·  本周分摊估算" : "Threads  ·  Weekly estimates");
            f.StartPosition = FormStartPosition.CenterScreen;
            f.TopMost = true;
            f.ClientSize = new Size(S(790), S(440));
            f.Font = new Font(zh ? "Microsoft YaHei UI" : "Segoe UI", 10);
            var search = new TextBox
            {
                Dock = DockStyle.Top
            };
            var tip = new Label
            {
                Dock = DockStyle.Top,
                Text = (zh ? "  搜索标题或 ID    ·    点击列名排序，双击查看    ·    金额按本机模型用量分摊，非实际扣款" : "  Search title or ID. Click a column to sort. Estimates use local activity only."),
                Height = S(35),
                TextAlign = ContentAlignment.MiddleLeft
            };
            var list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                ShowItemToolTips = true,
                MultiSelect = false,
                FullRowSelect = true,
                HideSelection = false
            };
            list.Columns.Add((zh ? "会话" : "Thread"), S(290));
            list.Columns.Add((zh ? "本周估算" : "Week est."), S(105), HorizontalAlignment.Right);
            list.Columns.Add((zh ? "占周额度" : "Quota share"), S(105), HorizontalAlignment.Right);
            list.Columns.Add((zh ? "最近活动" : "Last active"), S(140));
            list.Columns.Add((zh ? "会话 ID" : "Thread ID"), S(110));
            var ok = new Button
            {
                Dock = DockStyle.Bottom,
                Text = (zh ? "临时查看 · 切换聊天后自动跟随" : "View until the next chat switch"),
                Height = S(40),
                DialogResult = DialogResult.OK
            };
            f.Controls.AddRange(new Control[] { list, search, tip, ok });
            f.AcceptButton = ok;
            int sort = 3;
            bool desc = true;
            Row[] snapshot = null;
            Action filter = delegate
            {
                string selected = list.SelectedItems.Count == 0 ? id : ((Row)list.SelectedItems[0].Tag).key;
                snapshot = rows;
                list.BeginUpdate();
                list.Items.Clear();
                Func<Row, IComparable> field = r =>
                {
                    if (sort == 0)
                        return r.title;
                    if (sort == 1 || sort == 2)
                        return r.usd;
                    if (sort == 4)
                        return r.key;
                    return r.lastActivity;
                };
                foreach (var r in desc ? snapshot.OrderByDescending(field) : snapshot.OrderBy(field))
                {
                    if ((r.key + " " + r.title).IndexOf(search.Text.Trim(), StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    var item = new ListViewItem(new[] { String.IsNullOrWhiteSpace(r.title) ? (zh ? "未命名 · " : "Untitled · ") + r.key.Substring(0, 4) + "…" + r.key.Substring(30) : r.title, r.price, r.share, DateTimeOffset.Parse(r.lastActivity).LocalDateTime.ToString("MM/dd HH:mm"), r.key.Substring(0, 4) + "…" + r.key.Substring(30) })
                    {
                        Tag = r
                    };
                    item.ToolTipText = r.key;
                    list.Items.Add(item);
                    if (r.key == selected)
                        item.Selected = true;
                }

                if (list.SelectedItems.Count == 0 && list.Items.Count > 0)
                    list.Items[0].Selected = true;
                ok.Enabled = list.Items.Count > 0;
                list.EndUpdate();
            };
            filter();
            search.TextChanged += delegate
            {
                filter();
            };
            list.ColumnClick += (s, e) =>
            {
                desc = sort == e.Column ? !desc : e.Column != 0;
                sort = e.Column;
                filter();
            };
            list.DoubleClick += delegate
            {
                ok.PerformClick();
            };
            f.Shown += delegate
            {
                f.Activate();
                search.Focus();
            };
            using (var refresh = new System.Windows.Forms.Timer
            {
                Interval = 1500
            }

            )
            {
                refresh.Tick += delegate
                {
                    if (snapshot != rows)
                    {
                        var top = list.TopItem;
                        int n = top == null ? 0 : top.Index;
                        filter();
                        if (n >= 0 && n < list.Items.Count)
                            list.TopItem = list.Items[n];
                    }
                };
                refresh.Start();
                if (f.ShowDialog(this) == DialogResult.OK && list.SelectedItems.Count > 0)
                {
                    manual = true;
                    id = ((Row)list.SelectedItems[0].Tag).key;
                    sel = rows.FirstOrDefault(x => x.key == id);
                    Invalidate();
                    UpdateData();
                }
            }
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
            return;
        float x = e.X / scale, y = e.Y / scale;
        if (y < 46 && x > 298)
        {
            Close();
            return;
        }

        if (y < 46 && x > 260)
        {
            mini = !mini;
            Fit();
            return;
        }

        if (!mini && y >= 46 && y < 116)
        {
            if (manual && x < 245)
            {
                manual = false;
                MatchTitle();
                Invalidate();
                return;
            }

            dialog = true;
            try
            {
                Choose();
            }
            finally
            {
                picker = null;
                dialog = false;
                nextRead = DateTime.MinValue;
            }

            return;
        }

        if (!mini && y >= 339 && y < 375) { ChoosePlan(); return; }
        if (y > 410)
        {
            UpdateData();
            return;
        }

        dragging = true;
        try
        {
            ReleaseCapture();
            SendMessage(Handle, 161, 2, 0);
            if (!standalone) Remember();
        }
        finally
        {
            dragging = false;
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        if (args.Contains("--en"))
            zh = false;
        if (args.Contains("--zh"))
            zh = true;
        if (args.Contains("--demo"))
        {
            Demo();
            return;
        }

        try { Launch(); }
        catch (Exception ex)
        {
            MessageBox.Show((zh ? "启动失败，请检查本机缓存目录和安全软件。" : "Startup failed. Check your local cache and security software.")
                + Environment.NewLine + ex.Message, "Codex Thread Meter", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Environment.ExitCode = 1;
        }
    }
}
