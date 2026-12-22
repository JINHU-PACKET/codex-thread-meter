using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

partial class Meter
{
    // Render a repeatable example without reading the user's session index or starting ccusage.
    static void Demo()
    {
        using (var window = new Meter())
        {
            var root = Guid.NewGuid().ToString();
            var sample = MergeSegments(new[] {
                new Row {sessionId = root, totalTokens = 7},
                new Row {sessionId = root + "_" + Guid.NewGuid(), totalTokens = 10},
                new Row {sessionId = root + "_" + Guid.NewGuid(), totalTokens = 21}
            });
            if (sample.Length != 1 || sample[0].totalTokens != 38 || sample[0].key != root)
                throw new Exception("Segment merge failed");
            if (Dollars(Amount(20, 39)) != "$1.80" || Dollars(Amount(100, 39)) != "$9.00"
                || Dollars(Amount(200, 39)) != "$18.00") throw new Exception("Plan math failed");
            var a = new Row {
                sessionId = Guid.Empty.ToString(), title = zh ? "优化搜索" : "Search UI",
                inputTokens = 28700, cacheReadTokens = 382000, outputTokens = 7300,
                totalTokens = 418000, percent = 3.25, usd = .75
            };
            var b = new Row { sessionId = Guid.NewGuid().ToString(), title = "Tests" };
            window.rows = new[] {a, b};
            window.ApplyTitle("Tests");
            if (window.sel != b) throw new Exception("Thread match failed");
            window.ApplyTitle("Unknown");
            if (window.sel != null) throw new Exception("Unmatched thread retained a cost");
            window.ApplyTitle(a.title);
            if (window.sel != a) throw new Exception("Thread switch failed");
            window.day = new Row { totalTokens = 1826000 };
            window.week = new Period {
                stamp = new DateTime(2030, 1, 4, 12, 30, 0),
                reset = new DateTime(2030, 1, 8, 12, 0, 0), plan = "prolite", used_percent = 39
            };
            window.status = zh ? "示例数据  ·  每 5 秒更新" : "Sample data  ·  every 5 s";
            window.scale = 1.5f;
            window.Fit();
            using (var image = new Bitmap(window.Width, window.Height))
            {
                window.DrawToBitmap(image, window.ClientRectangle);
                image.Save(zh ? "demo-zh.png" : "demo-en.png", ImageFormat.Png);
            }
        }
    }
}

