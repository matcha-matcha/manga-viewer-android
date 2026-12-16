using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;

namespace MangaViewerClient;

/// <summary>サーバーのアドレスを選ぶ画面(ネットワークから自動で探せる)</summary>
public class ServerDialog : Form
{
    readonly TextBox box = new() { Dock = DockStyle.Fill };
    readonly ListBox list = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    readonly Label status = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    readonly Button scanBtn = new() { Text = "もう一度探す", AutoSize = true };
    readonly List<string> urls = new();
    public string Result;

    public ServerDialog(string current)
    {
        Text = "サーバーの選択";
        Font = new Font("Yu Gothic UI", 10f);
        Width = 560; Height = 420;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false;
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(12) };
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(new Label { Text = "ネットワークで見つかったサーバー(選んでください)", AutoSize = true }, 0, 0);
        t.Controls.Add(list, 0, 1);
        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        row.Controls.Add(scanBtn);
        t.Controls.Add(row, 0, 2);
        t.Controls.Add(new Label { Text = "見つからないときは、アドレスを直接入力(例: 192.168.1.100:8765)", AutoSize = true, Margin = new Padding(0, 10, 0, 0) }, 0, 3);
        t.Controls.Add(box, 0, 4);
        var btns = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true };
        var ok = new Button { Text = "接続", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "キャンセル", DialogResult = DialogResult.Cancel, AutoSize = true };
        btns.Controls.Add(cancel); btns.Controls.Add(ok);
        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(status, 0, 0);
        bottom.Controls.Add(btns, 1, 0);
        t.Controls.Add(bottom, 0, 5);
        Controls.Add(t);
        AcceptButton = ok; CancelButton = cancel;
        box.Text = current ?? "";
        list.SelectedIndexChanged += (s, e) => { if (list.SelectedIndex >= 0 && list.SelectedIndex < urls.Count) box.Text = urls[list.SelectedIndex]; };
        list.DoubleClick += (s, e) => { if (list.SelectedIndex >= 0) DialogResult = DialogResult.OK; };
        scanBtn.Click += async (s, e) => await ScanAsync();
        FormClosing += (s, e) => { if (DialogResult == DialogResult.OK) Result = box.Text.Trim(); };
        Shown += async (s, e) => await ScanAsync();
    }

    async Task ScanAsync()
    {
        scanBtn.Enabled = false;
        list.Items.Clear(); urls.Clear();
        status.Text = "ネットワークを探しています…";
        try
        {
            var found = await Task.Run(ScanNetwork);
            foreach (var (url, name) in found) { urls.Add(url); list.Items.Add($"{name}  ({url})"); }
            status.Text = found.Count > 0 ? $"{found.Count} 台見つかりました" : "見つかりませんでした";
            if (found.Count > 0 && string.IsNullOrWhiteSpace(box.Text)) list.SelectedIndex = 0;
        }
        catch (Exception ex) { status.Text = "探索に失敗: " + ex.Message; }
        scanBtn.Enabled = true;
    }

    static List<(string, string)> ScanNetwork()
    {
        var ips = new HashSet<string> { "127.0.0.1" };
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            foreach (var ua in nic.GetIPProperties().UnicastAddresses)
            {
                if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                var b = ua.Address.GetAddressBytes();
                if (b[0] == 127 || (b[0] == 169 && b[1] == 254)) continue;
                for (int i = 1; i < 255; i++) ips.Add($"{b[0]}.{b[1]}.{b[2]}.{i}");
            }
        }
        var res = new List<(string, string)>();
        using var hc = new HttpClient { Timeout = TimeSpan.FromMilliseconds(900) };
        Parallel.ForEach(ips, new ParallelOptions { MaxDegreeOfParallelism = 96 }, ip =>
        {
            try
            {
                var s = hc.GetStringAsync($"http://{ip}:8765/api/status").GetAwaiter().GetResult();
                using var d = JsonDocument.Parse(s);
                if (!d.RootElement.TryGetProperty("configured", out _)) return;
                var name = d.RootElement.TryGetProperty("name", out var n) ? n.GetString() : ip;
                lock (res) res.Add(($"{ip}:8765", name));
            }
            catch { }
        });
        res.Sort((a, b) => string.CompareOrdinal(a.Item1, b.Item1));
        return res;
    }
}
