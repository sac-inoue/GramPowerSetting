namespace GramBoost;

/// <summary>画面右下に結果を少しだけ出して消える小さな通知。</summary>
sealed class Toast : Form
{
    private const int ShowMs = 2500;

    public Toast(string message, bool ok)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = ok ? Color.FromArgb(0xDC, 0x26, 0x26) : Color.FromArgb(0x52, 0x52, 0x5B);
        Padding = new Padding(16, 12, 16, 12);

        Controls.Add(new Label
        {
            Text = message,
            AutoSize = true,
            ForeColor = Color.White,
            Font = new Font("Yu Gothic UI", 12f, FontStyle.Bold),
        });

        Load += (_, _) =>
        {
            var area = Screen.PrimaryScreen!.WorkingArea;
            Location = new Point(area.Right - Width - 16, area.Bottom - Height - 16);
        };
        Click += (_, _) => Close();
        var timer = new System.Windows.Forms.Timer { Interval = ShowMs };
        timer.Tick += (_, _) => Close();
        Shown += (_, _) => timer.Start();
        FormClosed += (_, _) => timer.Dispose();
    }

    // 表示しても他のウィンドウからフォーカスを奪わない
    protected override bool ShowWithoutActivation => true;
}
