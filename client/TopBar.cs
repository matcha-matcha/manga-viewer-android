namespace MangaViewerClient;

/// <summary>全画面のとき、マウスを画面の一番上に持っていくと出る「最小化・元に戻す・閉じる」バー</summary>
public class TopBar : Form
{
    public TopBar(Action minimize, Action restore, Action close)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(30, 30, 34);
        Height = 40;
        var title = new Label
        {
            Text = "  まんがビューワー",
            Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(200, 200, 205),
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Yu Gothic UI", 10f),
        };
        Controls.Add(title);
        // Dock=Right は後から追加したものほど右に並ぶ。Windows標準の「最小化・元に戻す・閉じる」の順にする
        Controls.Add(Btn("—", minimize, false));
        Controls.Add(Btn("❐", restore, false));
        Controls.Add(Btn("✕", close, true));
        title.SendToBack();
    }

    static Button Btn(string text, Action act, bool danger)
    {
        var b = new Button
        {
            Text = text,
            Dock = DockStyle.Right,
            Width = 64,
            FlatStyle = FlatStyle.Flat,
            ForeColor = Color.White,
            BackColor = Color.FromArgb(30, 30, 34),
            Font = new Font("Segoe UI Symbol", 11f),
            TabStop = false,
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = danger ? Color.FromArgb(200, 40, 40) : Color.FromArgb(70, 70, 78);
        b.Click += (s, e) => act();
        return b;
    }

    protected override bool ShowWithoutActivation => true;
}
