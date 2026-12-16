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
    readonly Label status = new() { TextAlign = ContentAlignment.MiddleLeft };
    readonly Button scanBtn = new() { Text = "もう一度探す", AutoSize = true };
    readonly List<string> urls = new();
    public string Result;

    public ServerDialog(string current)
    {
        Text = "サーバーの選択";
        AutoScaleMode = AutoScaleMode.Font;
        Font = new Font("Yu Gothic UI", 10f);
        ClientSize = new Size(640, 540);
        MinimumSize = new Size(560, 480);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false; MinimizeBox = false;
        var ok = new Button { Text = "接続", DialogResult = DialogResult.OK, Size = new Size(110, 36) };
        var cancel = new Button { Text = "キャンセル", DialogResult = DialogResult.Cancel, Size = new Size(110, 36) };

        // 下側: アドレス入力とボタン
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 150, Padding = new Padding(12) };
        var hint = new Label { Text = "見つからないときは、アドレスを直接入力(例: 192.168.1.100:8765)", Dock = DockStyle.Top, Height = 28 };
        box.Dock = DockStyle.Top;
        var btnRow = new Panel { Dock = DockStyle.Bottom, Height = 44 };
        cancel.Dock = DockStyle.Right; ok.Dock = DockStyle.Right;
        btnRow.Controls.Add(cancel);
        btnRow.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8 });
        btnRow.Controls.Add(ok);
        status.Dock = DockStyle.Fill;
        btnRow.Controls.Add(status);
        status.SendToBack();
        bottom.Controls.Add(btnRow);
        bottom.Controls.Add(box);
        bottom.Controls.Add(hint);
        hint.SendToBack();

        // 上側: 見つかったサーバー一覧
        var top = new Panel { Dock = DockStyle.Top, Height = 84, Padding = new Padding(12, 12, 12, 0) };
        scanBtn.AutoSize = false; scanBtn.Size = new Size(140, 34); scanBtn.Dock = DockStyle.Bottom;
        top.Controls.Add(scanBtn);
        top.Controls.Add(new Label { Text = "ネットワークで見つかったサーバー(選んでください)", Dock = DockStyle.Top, Height = 30 });
        var mid = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 8) };
        list.Dock = DockStyle.Fill;
        mid.Controls.Add(list);

        Controls.Add(mid);
        Controls.Add(top);
        Controls.Add(bottom);
        mid.BringToFront();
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
