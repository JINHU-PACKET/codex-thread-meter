using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Windows.Forms;
using System.Text.RegularExpressions;

partial class Meter
{
    static readonly string PlanFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CodexThreadMeter", "plan.txt");
    static int selectedPlan;

    static string PlanName(int price)
    {
        if (price == 0) return zh ? "自动" : "Auto";
        return (price == 20 ? "Plus $" : "Pro $") + price;
    }

    static double Amount(int monthly, double percent)
    {
        return monthly * 12.0 / 52 * percent / 100;
    }

    static string Dollars(double amount)
    {
        return "$" + amount.ToString("F2", CultureInfo.InvariantCulture);
    }

    static void LoadPlan()
    {
        try
        {
            int value;
            if (File.Exists(PlanFile) && int.TryParse(File.ReadAllText(PlanFile), out value)
                && (value == 20 || value == 100 || value == 200)) selectedPlan = value;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void ChoosePlan()
    {
        var menu = new ContextMenuStrip();
        dialog = true;
        foreach (int value in new[] { 0, 20, 100, 200 })
        {
            var item = new ToolStripMenuItem(PlanName(value)) { Checked = selectedPlan == value };
            item.Click += delegate {
                selectedPlan = value;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(PlanFile));
                    File.WriteAllText(PlanFile, value.ToString(CultureInfo.InvariantCulture));
                }
                catch (Exception) { MessageBox.Show(zh ? "无法保存套餐选择" : "Unable to save plan"); }
                Reprice();
                Invalidate();
                UpdateData();
            };
            menu.Items.Add(item);
        }
        menu.Closed += delegate { dialog = false; menu.Dispose(); };
        menu.Show(this, new System.Drawing.Point(S(16), S(366)));
    }

    void Reprice()
    {
        foreach (var r in rows)
            r.usd = week == null || week.monthly == 0 || r.percent < 0
                ? -1 : Amount(week.monthly, r.percent);
    }

    // A rolled-over thread can have both a stable thread UUID and a segment UUID.
    static readonly Regex ThreadId = new Regex(
        @"[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}", RegexOptions.IgnoreCase);

    static string KeyFor(string path)
    {
        var match = ThreadId.Match(path ?? "");
        return match.Success ? match.Value.ToLowerInvariant() : "";
    }

    static Row[] MergeSegments(Row[] raw)
    {
        return raw.Where(r => r.key.Length == 36).GroupBy(r => r.key)
            .Select(g => new Row {
                sessionId = g.Key,
                lastActivity = g.Max(x => x.lastActivity),
                totalTokens = g.Sum(x => x.totalTokens),
                inputTokens = g.Sum(x => x.inputTokens),
                cacheReadTokens = g.Sum(x => x.cacheReadTokens),
                outputTokens = g.Sum(x => x.outputTokens)
            }).OrderByDescending(r => r.lastActivity).ToArray();
    }
}
