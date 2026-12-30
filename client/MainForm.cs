using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace MangaViewerClient;

public class Config
{
    public string Server { get; set; } = "";
    public int X { get; set; } = -1;
    public int Y { get; set; } = -1;
    public int W { get; set; } = 1100;
    public int H { get; set; } = 800;
    public bool Max { get; set; }
    public bool Full { get; set; }
}

public class MainForm : Form
{
    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MangaViewerClient");
    static readonly string CfgPath = Path.Combine(Dir, "config.json");
    const string Repo = "matcha-matcha/manga-viewer-android";

    Config cfg = new();
    readonly WebView2 wv = new() { Dock = DockStyle.Fill };
    bool full;
    bool wasMax;          // 最小化する前が最大化だったか
    string scriptId;
    TopBar bar;
    readonly System.Windows.Forms.Timer edgeTimer = new() { Interval = 120 };
    FormWindowState prevState;
    Rectangle prevBounds;
    FormBorderStyle prevBorder;

    public static int Build
    {
        get { try { return Assembly.GetExecutingAssembly().GetName().Version.Revision; } catch { return 0; } }
    }

    const string Js = @"
(function(){
 if (window.MangaApp) return;
 var post=function(m){ try{ window.chrome.webview.postMessage(m); }catch(e){} };
 window.__fs = __FULL__;
 // 起動して最初に開いたときだけ、画面側の全画面の記憶をアプリの状態に合わせる
 try{ if(!sessionStorage.getItem('mv_fsinit')){ sessionStorage.setItem('mv_fsinit','1'); localStorage.setItem('mv_wantfull', window.__fs?'1':'0'); } }catch(e){}
 window.MangaApp = {
  appName:function(){ return 'Windowsクライアント'; },
  appBuild:function(){ return __BUILD__; },
  changeServer:function(){ post('changeServer'); },
  checkUpdate:function(){ post('checkUpdate'); },
  isFullscreen:function(){ return window.__fs===true; },
  setFullscreen:function(on){ post(on?'fsOn':'fsOff'); }
 };
 // 古い画面(サーバー未更新)でも動くよう、ページ内の全画面をアプリの全画面に置き換える
 try{
  Object.defineProperty(document,'fullscreenElement',{get:function(){ return window.__fs?document.documentElement:null; },configurable:true});
  Object.defineProperty(document,'fullscreenEnabled',{get:function(){ return true; },configurable:true});
 }catch(e){}
 Element.prototype.requestFullscreen=function(){ post('fsOn'); return Promise.resolve(); };
 document.exitFullscreen=function(){
  var st=''; try{ st=new Error().stack||''; }catch(e){}
  if(st.indexOf('leaveReader')<0) post('fsOff');     // 巻や画面の移動で自動的に呼ばれる解除は無視
  return Promise.resolve();
 };
 window.addEventListener('keydown',function(e){ if(e.key==='F11'){ e.preventDefault(); post('fsToggle'); } },true);
})();";

    public MainForm()
    {
        Text = "まんがビューワー";
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath); } catch { }
        BackColor = Color.Black;
        StartPosition = FormStartPosition.Manual;
        LoadConfig();
        bool saved = !(cfg.X == -1 && cfg.Y == -1);      // -1,-1 = まだ記憶なし(左や上のモニターでは負の値になる)
        var wa = (saved ? Screen.FromRectangle(new Rectangle(cfg.X, cfg.Y, cfg.W, cfg.H)) : Screen.PrimaryScreen).WorkingArea;
        int w = Math.Max(480, Math.Min(cfg.W, wa.Width)), h = Math.Max(360, Math.Min(cfg.H, wa.Height));
        int x = saved ? cfg.X : wa.Left + (wa.Width - w) / 2, y = saved ? cfg.Y : wa.Top + (wa.Height - h) / 2;
        var r = new Rectangle(x, y, w, h);
        if (!Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(r))) r = new Rectangle(wa.Left + 40, wa.Top + 40, w, h);
        Bounds = r;
        if (cfg.Max) WindowState = FormWindowState.Maximized;
        Controls.Add(wv);
        bar = new TopBar(() => { HideBar(); WindowState = FormWindowState.Minimized; }, () => SetFull(false), () => Close()) { Owner = this };
        edgeTimer.Tick += (s2, e2) => EdgeTick();
        edgeTimer.Start();
        Resize += (s, e) => { if (!full && WindowState != FormWindowState.Minimized) wasMax = WindowState == FormWindowState.Maximized; };
        Shown += async (s, e) => { if (cfg.Full) SetFull(true); await InitAsync(); };
        FormClosing += (s, e) => SaveConfig();
    }

    void LoadConfig()
    {
        try { if (File.Exists(CfgPath)) cfg = JsonSerializer.Deserialize<Config>(File.ReadAllText(CfgPath)) ?? new Config(); }
        catch { cfg = new Config(); }
    }

    void SaveConfig()
    {
        try
        {
            // 全画面のときは、全画面にする前の位置・大きさも一緒に覚える(解除したときに戻れるように)
            var b = full ? prevBounds : WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            cfg.X = b.X; cfg.Y = b.Y; cfg.W = b.Width; cfg.H = b.Height;
            cfg.Max = full ? prevState == FormWindowState.Maximized
                    : WindowState == FormWindowState.Maximized || (WindowState == FormWindowState.Minimized && wasMax);
            cfg.Full = full;
            Directory.CreateDirectory(Dir);
            File.WriteAllText(CfgPath, JsonSerializer.Serialize(cfg));
        }
        catch { }
    }

    static string NormalizeUrl(string s)
    {
        s = (s ?? "").Trim();
        if (s.Length == 0) return "";
        if (!s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) s = "http://" + s;
        if (!s.EndsWith("/")) s += "/";
        return s;
    }

    async Task InitAsync()
    {
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Dir, "webview"));
            await wv.EnsureCoreWebView2Async(env);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "表示部品(WebView2)を起動できません。\nWindowsを最新にするか、Microsoft Edge WebView2 ランタイムを入れてください。\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
            return;
        }
        var c = wv.CoreWebView2;
        c.Settings.AreDefaultContextMenusEnabled = false;
        c.Settings.IsZoomControlEnabled = false;
        c.Settings.AreBrowserAcceleratorKeysEnabled = false;
        c.Settings.IsStatusBarEnabled = false;
        c.WebMessageReceived += async (s, e) =>
        {
            string m; try { m = e.TryGetWebMessageAsString(); } catch { return; }
            switch (m)
            {
                case "changeServer": ChooseServer(); break;
                case "checkUpdate": await CheckUpdateAsync(); break;
                case "fsOn": SetFull(true); break;
                case "fsOff": SetFull(false); break;
                case "fsToggle": SetFull(!full); break;
                case "retry": Navigate(); break;
            }
        };
        // ページ内の全画面表示が始まったらウィンドウも全画面にする。ページ側の全画面が終わっても、ウィンドウは戻さない
        // (巻の移動などでページ側の全画面が外れても、全画面を保つ。解除は F11 かアプリの全画面スイッチ)
        c.ContainsFullScreenElementChanged += (s, e) => { if (c.ContainsFullScreenElement) SetFull(true); };
        c.NavigationCompleted += (s, e) =>
        {
            if (!e.IsSuccess && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled && !(c.Source ?? "").StartsWith("about:")) ShowError();
            else _ = c.ExecuteScriptAsync("window.__fs=" + (full ? "true" : "false"));
        };
        c.NewWindowRequested += (s, e) => { e.Handled = true; };
        if (string.IsNullOrWhiteSpace(cfg.Server) && !ChooseServer(true)) { Close(); return; }
        Navigate();
    }

    async void Navigate()
    {
        var u = NormalizeUrl(cfg.Server);
        if (u.Length == 0) { ChooseServer(); return; }
        try
        {
            var c = wv.CoreWebView2;
            if (scriptId != null) c.RemoveScriptToExecuteOnDocumentCreated(scriptId);
            scriptId = await c.AddScriptToExecuteOnDocumentCreatedAsync(Js.Replace("__BUILD__", Build.ToString()).Replace("__FULL__", full ? "true" : "false"));
            c.Navigate(u);
        }
        catch { ShowError(); }
    }

    void ShowError()
    {
        var html = "<meta charset='utf-8'><body style='background:#111;color:#eee;font:16px sans-serif;text-align:center;padding-top:15vh'>" +
                   "<h2>サーバーにつながりません</h2><p>" + System.Net.WebUtility.HtmlEncode(cfg.Server) + "</p>" +
                   "<p>サーバーのPCが起動しているか、同じネットワークにいるか確認してください。</p>" +
                   "<p><button style='font-size:18px;padding:10px 24px' onclick=\"chrome.webview.postMessage('retry')\">もう一度つなぐ</button> " +
                   "<button style='font-size:18px;padding:10px 24px' onclick=\"chrome.webview.postMessage('changeServer')\">サーバーを選び直す</button></p>";
        wv.CoreWebView2.NavigateToString(html);
    }

    bool ChooseServer(bool first = false)
    {
        using var dlg = new ServerDialog(cfg.Server);
        if (dlg.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dlg.Result)) return false;
        cfg.Server = dlg.Result;
        SaveConfig();
        if (!first) Navigate();
        return true;
    }

    void HideBar() { if (bar != null && bar.Visible) bar.Hide(); }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

    void EdgeTick()
    {
        if (!full || WindowState == FormWindowState.Minimized) { HideBar(); return; }
        var fg = GetForegroundWindow();
        if (fg != Handle && !(bar.Visible && fg == bar.Handle)) { HideBar(); return; }   // ほかのアプリを使っている間はバーを出さない
        var p = Cursor.Position;
        var scr = Screen.FromControl(this).Bounds;
        if (!bar.Visible)
        {
            if (p.Y <= scr.Top + 1 && p.X >= scr.Left && p.X < scr.Right)
            {
                bar.Bounds = new Rectangle(scr.Left, scr.Top, scr.Width, 40);
                bar.Show();
            }
        }
        else if (p.Y > scr.Top + bar.Height + 8) HideBar();
    }

    void SetFull(bool on)
    {
        if (on == full) return;
        full = on;
        if (!on) HideBar();
        if (on)
        {
            prevState = WindowState;
            prevBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            prevBorder = FormBorderStyle;
            var b = Screen.FromControl(this).Bounds;
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.None;
            Bounds = b;
        }
        else
        {
            FormBorderStyle = prevBorder;
            WindowState = FormWindowState.Normal;
            Bounds = prevBounds;
            if (prevState == FormWindowState.Maximized) WindowState = FormWindowState.Maximized;
        }
        try { _ = wv.CoreWebView2?.ExecuteScriptAsync("window.__fs=" + (on ? "true" : "false") + ";try{localStorage.setItem('mv_wantfull','" + (on ? "1" : "0") + "')}catch(e){}"); } catch { }
    }

    async Task CheckUpdateAsync()
    {
        try
        {
            using var hc = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            hc.DefaultRequestHeaders.UserAgent.ParseAdd("MangaViewerClient");
            var js = await hc.GetStringAsync($"https://api.github.com/repos/{Repo}/releases?per_page=30");
            using var doc = JsonDocument.Parse(js);
            int best = 0; string url = null;
            foreach (var r in doc.RootElement.EnumerateArray())
            {
                var tag = r.GetProperty("tag_name").GetString() ?? "";
                if (!tag.StartsWith("client-") || !int.TryParse(tag.Substring(7), out var n) || n <= best) continue;
                foreach (var a in r.GetProperty("assets").EnumerateArray())
                    if (a.GetProperty("name").GetString() == "MangaViewerClient.exe") { best = n; url = a.GetProperty("browser_download_url").GetString(); }
            }
            if (url == null) { MessageBox.Show(this, "更新情報が見つかりませんでした。", Text); return; }
            if (best <= Build) { MessageBox.Show(this, $"最新版です (build {Build})。", Text); return; }
            if (MessageBox.Show(this, $"新しいバージョン (build {best}) があります。\n今のバージョン: build {Build}\n\n更新しますか?(自動で再起動します)", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            var tmp = Path.Combine(Path.GetTempPath(), "MangaViewerClient_new.exe");
            using (var resp = await hc.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                await using var fs = File.Create(tmp);
                await resp.Content.CopyToAsync(fs);
            }
            var exe = Environment.ProcessPath;
            var bat = Path.Combine(Path.GetTempPath(), "MangaViewerClient_update.bat");
            File.WriteAllText(bat,
                "@echo off\r\ntimeout /t 2 /nobreak >nul\r\n:retry\r\ncopy /y \"" + tmp + "\" \"" + exe + "\" >nul 2>&1\r\nif errorlevel 1 (\r\n timeout /t 1 /nobreak >nul\r\n goto retry\r\n)\r\nstart \"\" \"" + exe + "\"\r\ndel \"" + tmp + "\"\r\ndel \"%~f0\"\r\n",
                System.Text.Encoding.Default);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c \"" + bat + "\"") { CreateNoWindow = true, UseShellExecute = false });
            SaveConfig();
            Application.Exit();
        }
        catch (Exception ex) { MessageBox.Show(this, "更新の確認に失敗しました。\n" + ex.Message, Text); }
    }
}
