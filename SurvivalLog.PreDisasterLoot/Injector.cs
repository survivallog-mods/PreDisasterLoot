using System;
using System.Reflection;
using Il2CppInterop.Runtime;

namespace SurvivalLog.PreDisasterLoot;

internal static class Injector
{
    private const string ResourceName = "SurvivalLog.PreDisasterLoot.page.js";
    private const int MountCheckTicks = 6;

    private static string _pageJsJson;
    private static bool _pageJsWarned;
    private static bool _warnInstall;
    private static bool _warnPush;
    private static bool _warnMount;
    private static bool _warnPoll;
    private static string _stateSig = "";
    private static int _onTicks;

    internal static void Tick()
    {
        if (!PreDisasterLootPlugin.Enabled.Value) return;
        var web = GetWebView();
        if (web == null) return;
        if (_pageJsJson == null && !LoadPageJs()) return;

        var install =
            "(function(){var f=document.getElementById('CoreUI0');" +
            "if(!f||!f.contentWindow)return 0;" +
            "var w=f.contentWindow;if(w.__PdlInstalled)return 1;" +
            "w.eval(" + _pageJsJson + ");return 2;})()";
        try
        {
            web.ExecuteJavaScript(install, DelegateSupport.ConvertDelegate<Il2CppSystem.Action<string>>(
                new Action<string>(s => { int v; if (int.TryParse(s, out v) && v == 2) _stateSig = ""; })));
        }
        catch (Exception e) { WarnOnce(ref _warnInstall, "注入异常", e); }

        LootContext ctx = null;
        LootAvail avail;
        try
        {
            ctx = LootContextResolver.Resolve();
            avail = LootContextResolver.Check(ctx);
        }
        catch
        {
            avail = LootAvail.NotReady;
        }
        bool on = avail == LootAvail.Shop;
        var sig = avail + ":" + (ctx?.MapId ?? 0) + ":" + ((ctx?.Trunk ?? 0) > 0);

        if (sig != _stateSig)
        {
            _stateSig = sig;
            _onTicks = 0;
            PreDisasterLootPlugin.Log.LogInfo("[PdlLoot] 状态 " + sig + " | " + LootContextResolver.Describe(ctx));
            Push("__pdlState", "{\"on\":" + Bool(on) + ",\"diag\":\"" + JsEscape(sig + " | " + LootContextResolver.Describe(ctx)) + "\"}");
        }
        if (!on || ++_onTicks != MountCheckTicks) return;

        const string probe =
            "(function(){var f=document.getElementById('CoreUI0');var w=f&&f.contentWindow;" +
            "return (w&&w.__PdlInstalled&&!w.document.getElementById('pdlLootBtn'))?1:0;})()";
        try
        {
            web.ExecuteJavaScript(probe, DelegateSupport.ConvertDelegate<Il2CppSystem.Action<string>>(
                new Action<string>(s => { if (s == "1") WarnOnce(ref _warnMount, "未找到按钮挂载点", null); })));
        }
        catch (Exception e) { WarnOnce(ref _warnMount, "挂载点探测异常", e); }
    }

    private const string PollScript =
        "(function(){var f=document.getElementById('CoreUI0');var w=f&&f.contentWindow;if(!w||!w.__pdlReq)return 0;" +
        "var r=w.__pdlReq;w.__pdlReq='';return r==='scan'?1:(r==='run'?2:0);})()";

    internal static void PollRequest()
    {
        if (!PreDisasterLootPlugin.Enabled.Value) return;
        try
        {
            var web = GetWebView();
            if (web == null) return;
            web.ExecuteJavaScript(PollScript, DelegateSupport.ConvertDelegate<Il2CppSystem.Action<string>>(
                new Action<string>(s =>
                {
                    if (s == "1") LootEngine.Enqueue(LootReq.Scan);
                    else if (s == "2") LootEngine.Enqueue(LootReq.Run);
                })));
        }
        catch (Exception e) { WarnOnce(ref _warnPoll, "轮询异常", e); }
    }

    internal static void PushAsk(LootResult r)
    {
        Push("__pdlAsk", "{\"ground\":" + r.Ground + ",\"box\":" + r.Box + ",\"reward\":" + r.Reward + ",\"trunk\":" + Bool(r.HasTrunk) + "}");
    }

    internal static void PushResult(LootResult r)
    {
        Push("__pdlResult", "{\"bag\":" + r.Bag + ",\"trunk\":" + r.TrunkCount + ",\"dropped\":" + r.Dropped
            + ",\"left\":" + r.Left + ",\"stuck\":" + r.Stuck + ",\"ms\":" + r.Ms + "}");
    }

    internal static void PushDiag(string text)
    {
        try
        {
            var web = GetWebView();
            if (web == null) return;
            web.ExecuteJavaScript(
                "(function(){var f=document.getElementById('CoreUI0');var w=f&&f.contentWindow;" +
                "if(w&&w.__PdlInstalled)w.__pdlDiagText=\"" + JsEscape(text ?? "") + "\";})()", null);
        }
        catch { }
    }

    internal static void PushToast(string text)
    {
        Push("__pdlToast", "{\"text\":\"" + JsEscape(text ?? "") + "\"}");
    }

    private static string Bool(bool v)
    {
        return v ? "true" : "false";
    }

    private static void Push(string func, string args)
    {
        try
        {
            var web = GetWebView();
            if (web == null) return;
            var js =
                "(function(){try{var f=document.getElementById('CoreUI0');if(!f||!f.contentWindow)return 0;" +
                "var w=f.contentWindow;if(!w.__PdlInstalled)return 0;if(typeof w." + func + "!=='function')return 1;" +
                "w." + func + "(" + args + ");return 2;}catch(e){return 1}})()";
            web.ExecuteJavaScript(js, DelegateSupport.ConvertDelegate<Il2CppSystem.Action<string>>(
                new Action<string>(s => { if (s == "1") WarnOnce(ref _warnPush, "推送失败: " + func, null); })));
        }
        catch (Exception e) { WarnOnce(ref _warnPush, "推送异常: " + func, e); }
    }

    private static bool LoadPageJs()
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
            if (stream == null)
            {
                if (!_pageJsWarned)
                {
                    _pageJsWarned = true;
                    PreDisasterLootPlugin.Log.LogWarning("[PdlLoot] 内嵌资源 " + ResourceName + " 缺失；实际资源: " +
                        string.Join(", ", Assembly.GetExecutingAssembly().GetManifestResourceNames()));
                }
                return false;
            }
            using var reader = new System.IO.StreamReader(stream, System.Text.Encoding.UTF8);
            _pageJsJson = "\"" + JsEscape(reader.ReadToEnd()) + "\"";
            return true;
        }
        catch (Exception e)
        {
            if (!_pageJsWarned) { _pageJsWarned = true; PreDisasterLootPlugin.Log.LogWarning("[PdlLoot] 读取 page.js 失败: " + e.Message); }
            return false;
        }
    }

    private static string JsEscape(string s)
    {
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");
    }

    private static void WarnOnce(ref bool flag, string what, Exception e)
    {
        if (flag) return;
        flag = true;
        PreDisasterLootPlugin.Log.LogWarning("[PdlLoot] " + what + (e != null ? ": " + e.Message : ""));
    }

    internal static Vuplex.WebView.IWebView GetWebView()
    {
        try
        {
            if (!GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.ReduxUI.ReduxUISystem>.IsInstanceCreated) return null;
            var rus = GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.ReduxUI.ReduxUISystem>.Instance;
            return rus?.GetWebUILayer()?.canvasWebViewPrefab?.WebView;
        }
        catch { return null; }
    }
}
