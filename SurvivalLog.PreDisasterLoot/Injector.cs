using System;
using System.Reflection;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using GameCore.HotUpdate.ReduxUI;
using Il2CppInterop.Runtime;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Vuplex.WebView;

namespace SurvivalLog.PreDisasterLoot;

internal static class Injector
{
    private const string ResourceName = "SurvivalLog.PreDisasterLoot.page.js";
    private const long EventEntityId = -0x50444C01L;
    private const string MsgType = "PDL_LOOT";
    private const string CoreUiReadyPrefix = "2\x1ECoreUI0\x1E";
    private const string CoreUiMsgPrefix = "3\x1ECoreUI0\x1E" + MsgType + "\x1E";

    private static string _pageJsJson;
    private static bool _pageJsWarned;
    private static bool _warnInstall;
    private static bool _warnPush;
    private static bool _warnHook;
    private static bool _installed;
    private static bool _preDisaster;
    private static bool _lastOn;
    private static bool _syncPending;
    private static bool _forceInstall;
    private static bool _coreUiCallbackBound;
    private static int _syncGen;
    private static int _pendingGen;
    private static string _pendingSig = "";
    private static bool _pendingOn;
    private static string _stateSig = "";
    private static string _loggedSig = "";
    private static long _activeWorldId;
    private static long _sleepWorldId;
    private static IntPtr _dispatcherPtr;
    private static IntPtr _webViewPtr;
    private static IntPtr _boundVmPtr;
    private static IWebView _webView;

    private static UnityAction<Scene, LoadSceneMode> _sceneLoadedHandler;
    private static Il2CppSystem.Action _loadingEndHandler;
    private static Il2CppSystem.Action _battleLoadReadyHandler;
    private static Il2CppSystem.Action _mapJumpFinishedHandler;
    private static Il2CppSystem.Action<int> _updateMapConfigIdHandler;
    private static Il2CppSystem.Action _disasterTransitionHandler;
    private static Il2CppSystem.EventHandler<EventArgs<string>> _webMessageHandler;
    private static Il2CppSystem.Action<string> _coreUiCallbackHandler;

    internal static void Install()
    {
        if (_installed || !PreDisasterLootPlugin.Enabled.Value) return;
        _installed = true;
        try
        {
            _sceneLoadedHandler = DelegateSupport.ConvertDelegate<UnityAction<Scene, LoadSceneMode>>(
                new Action<Scene, LoadSceneMode>(OnSceneLoaded));
            SceneManager.add_sceneLoaded(_sceneLoadedHandler);
        }
        catch (Exception e) { WarnOnce(ref _warnHook, "场景事件订阅失败", e); }
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureEventHooks();
        try
        {
            if (!BaseSingleton<BattleLogicWorld>.IsInstanceCreated)
            {
                _preDisaster = false;
                _lastOn = false;
                _syncGen++;
                _pendingGen = 0;
                _stateSig = "";
                _loggedSig = "";
                _activeWorldId = 0;
                _sleepWorldId = 0;
                DetachWebView();
                ClearCallbackBind();
            }
        }
        catch { }
    }

    private static void EnsureEventHooks()
    {
        if (!PreDisasterLootPlugin.Enabled.Value) return;
        try
        {
            var ed = BaseSingleton<EventDispatcher>.Instance;
            if (ed == null || ed.Pointer == _dispatcherPtr) return;

            _loadingEndHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(OnBattleEnter));
            _battleLoadReadyHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(OnBattleEnter));
            _mapJumpFinishedHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(OnMapChanged));
            _updateMapConfigIdHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action<int>>(new Action<int>(_ => OnMapChanged()));
            _disasterTransitionHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(OnDisasterTransition));

            ed.RegisterNotify_Global(EventEntityId, EnumNotify_Common.LoadingEnd, _loadingEndHandler);
            ed.RegisterNotify_Global(EventEntityId, EnumNotify_Lifecycle.BattleLoadReady, _battleLoadReadyHandler);
            ed.RegisterNotify_Global(EventEntityId, EnumNotify_MapJump.MapJumpFinished, _mapJumpFinishedHandler);
            ed.RegisterNotify_Global<int>(EventEntityId, EnumNotify_MapJump.UpdateMapConfigId, _updateMapConfigIdHandler);
            ed.RegisterNotify_Global(EventEntityId, EnumNotify_Disaster.DisasterTransitionStart, _disasterTransitionHandler);
            _dispatcherPtr = ed.Pointer;
        }
        catch (Exception e) { WarnOnce(ref _warnHook, "游戏事件注册异常", e); }
    }

    private static void OnBattleEnter()
    {
        if (!PreDisasterLootPlugin.Enabled.Value) return;
        if (!BaseSingleton<BattleLogicWorld>.IsInstanceCreated) return;
        long wid = CurrentWorldId();
        if (!IsPreDisasterNow())
        {
            _preDisaster = false;
            _lastOn = false;
            _syncGen++;
            _pendingGen = 0;
            _stateSig = "";
            _loggedSig = "";
            _activeWorldId = 0;
            DetachWebView();
            ClearCallbackBind();
            if (wid != _sleepWorldId)
            {
                _sleepWorldId = wid;
                PreDisasterLootPlugin.Log.LogInfo("[PdlLoot] 非灾前档，休眠");
            }
            return;
        }
        _sleepWorldId = 0;
        bool newWorld = !_preDisaster || wid != _activeWorldId;
        if (newWorld)
        {
            _activeWorldId = wid;
            _syncGen++;
            _pendingGen = 0;
            _stateSig = "";
            _loggedSig = "";
            ClearCallbackBind();
        }
        _preDisaster = true;
        AttachWebView();
        ScheduleSync(newWorld || string.IsNullOrEmpty(_stateSig));
    }

    private static void OnMapChanged()
    {
        if (!_preDisaster || !PreDisasterLootPlugin.Enabled.Value) return;
        ScheduleSync(false);
    }

    private static void OnDisasterTransition()
    {
        if (!_preDisaster) return;
        _preDisaster = false;
        _syncGen++;
        _pendingGen = 0;
        DetachWebView();
        ClearCallbackBind();
        _stateSig = "NotPreDisaster";
        _loggedSig = _stateSig;
        if (_lastOn)
        {
            _lastOn = false;
            Push("__pdlState", "{\"on\":false,\"diag\":\"NotPreDisaster\"}");
        }
        PreDisasterLootPlugin.Log.LogInfo("[PdlLoot] 灾变过渡，进入休眠");
    }

    private static void ScheduleSync(bool forceInstall)
    {
        _syncPending = true;
        if (forceInstall) _forceInstall = true;
        PdlRunner.Wake();
    }

    internal static void FlushSync()
    {
        if (!_syncPending) return;
        bool force = _forceInstall;
        _syncPending = false;
        _forceInstall = false;
        if (!_preDisaster || !PreDisasterLootPlugin.Enabled.Value) return;

        AttachWebView();
        if (!BindCoreUiCallback()) return;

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
        if (avail == LootAvail.NotPreDisaster)
        {
            OnDisasterTransition();
            return;
        }

        bool on = avail == LootAvail.Shop;
        var sig = avail + ":" + (ctx?.MapId ?? 0) + ":" + ((ctx?.Trunk ?? 0) > 0);
        if (!force && sig == _stateSig) return;

        var web = GetWebView();
        if (web == null) return;
        if (_pageJsJson == null && !LoadPageJs()) return;

        var diag = sig + " | " + LootContextResolver.Describe(ctx);
        if (sig != _loggedSig)
        {
            _loggedSig = sig;
            PreDisasterLootPlugin.Log.LogInfo("[PdlLoot] 状态 " + diag);
        }

        int gen = ++_syncGen;
        _pendingGen = gen;
        _pendingSig = sig;
        _pendingOn = on;
        var stateArg = "{\"on\":" + Bool(on) + ",\"diag\":\"" + JsEscape(diag) + "\"}";
        var script =
            "(function(){try{var f=document.getElementById('CoreUI0');" +
            "if(!f||!f.contentWindow)return;" +
            "var w=f.contentWindow;" +
            "if(!w.document||!w.document.body||w.location.href==='about:blank')return;" +
            "if(!w.__PdlInstalled){w.eval(" + _pageJsJson + ");}" +
            "if(typeof w.__pdlState==='function')w.__pdlState(" + stateArg + ");" +
            "if(window.vuplex&&window.vuplex.postMessage)window.vuplex.postMessage('3\\x1ECoreUI0\\x1E" + MsgType + "\\x1E{\"ack\":1,\"gen\":" + gen + "}');" +
            "}catch(e){}})()";
        try
        {
            web.ExecuteJavaScript(script, null);
        }
        catch (Exception e) { WarnOnce(ref _warnInstall, "注入异常", e); }
    }

    private static void AttachWebView()
    {
        var web = GetWebView();
        if (web == null) return;
        if (web.Pointer == _webViewPtr) return;
        DetachWebView();
        try
        {
            _webMessageHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.EventHandler<EventArgs<string>>>(
                new Action<Il2CppSystem.Object, EventArgs<string>>(OnWebMessage));
            web.add_MessageEmitted(_webMessageHandler);
            _webView = web;
            _webViewPtr = web.Pointer;
        }
        catch (Exception e) { WarnOnce(ref _warnHook, "WebView 事件订阅失败", e); }
    }

    private static void DetachWebView()
    {
        _syncGen++;
        _pendingGen = 0;
        if (_webView == null || _webMessageHandler == null)
        {
            _webView = null;
            _webViewPtr = IntPtr.Zero;
            return;
        }
        try { _webView.remove_MessageEmitted(_webMessageHandler); } catch { }
        _webView = null;
        _webViewPtr = IntPtr.Zero;
    }

    private static bool BindCoreUiCallback()
    {
        bool pagePresent = false;
        try
        {
            if (!BaseSingleton<ReduxUISystem>.IsInstanceCreated) return false;
            var map = BaseSingleton<ReduxUISystem>.Instance?.GetWebUILayer()?.PageMap;
            if (map == null || !map.TryGetValue("CoreUI0", out var vm) || vm == null) return false;
            pagePresent = true;
            if (vm.Pointer == _boundVmPtr && _coreUiCallbackBound
                && vm.callbackMap != null && vm.callbackMap.ContainsKey(MsgType))
                return true;

            _coreUiCallbackHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action<string>>(
                new Action<string>(OnLootMessage));
            vm.RegisterCallback(MsgType, _coreUiCallbackHandler);
            _boundVmPtr = vm.Pointer;
            _coreUiCallbackBound = true;
            return true;
        }
        catch (Exception e)
        {
            _coreUiCallbackBound = false;
            WarnOnce(ref _warnHook, "CoreUI0 回调绑定异常（已切消息兜底）", e);
            return pagePresent;
        }
    }

    private static void ClearCallbackBind()
    {
        _boundVmPtr = IntPtr.Zero;
        _coreUiCallbackBound = false;
    }

    private static void OnWebMessage(Il2CppSystem.Object sender, EventArgs<string> e)
    {
        if (!_preDisaster || !PreDisasterLootPlugin.Enabled.Value) return;
        var msg = e?.Value;
        if (string.IsNullOrEmpty(msg) || msg.Length < 2 || msg[1] != '\x1E') return;
        char kind = msg[0];
        if (kind == '2' && msg.StartsWith(CoreUiReadyPrefix, StringComparison.Ordinal))
        {
            _syncGen++;
            _pendingGen = 0;
            ClearCallbackBind();
            ScheduleSync(true);
            return;
        }
        if (kind == '1')
        {
            _syncGen++;
            _pendingGen = 0;
            ClearCallbackBind();
            ScheduleSync(true);
            return;
        }
        if (!_coreUiCallbackBound && kind == '3' && msg.StartsWith(CoreUiMsgPrefix, StringComparison.Ordinal))
        {
            OnLootMessage(msg.Substring(CoreUiMsgPrefix.Length));
        }
    }

    private static void OnLootMessage(string json)
    {
        if (!_preDisaster || !PreDisasterLootPlugin.Enabled.Value || string.IsNullOrEmpty(json)) return;
        if (json.IndexOf("\"ack\"", StringComparison.Ordinal) >= 0)
        {
            if (_pendingGen > 0 && ExtractInt(json, "gen") == _pendingGen)
            {
                _stateSig = _pendingSig;
                _lastOn = _pendingOn;
            }
            return;
        }
        if (json.IndexOf("\"run\"", StringComparison.Ordinal) >= 0)
            LootEngine.Enqueue(LootReq.Run);
        else if (json.IndexOf("\"scan\"", StringComparison.Ordinal) >= 0)
            LootEngine.Enqueue(LootReq.Scan);
    }

    private static int ExtractInt(string json, string field)
    {
        var tag = "\"" + field + "\"";
        int p = json.IndexOf(tag, StringComparison.Ordinal);
        if (p < 0) return 0;
        int c = json.IndexOf(':', p + tag.Length);
        if (c < 0) return 0;
        int s = c + 1;
        while (s < json.Length && (char.IsWhiteSpace(json[s]) || json[s] == '"')) s++;
        int v = 0;
        bool any = false;
        while (s < json.Length && char.IsDigit(json[s])) { v = v * 10 + (json[s] - '0'); s++; any = true; }
        return any ? v : 0;
    }

    private static bool IsPreDisasterNow()
    {
        try
        {
            if (!BaseSingleton<BattleLogicWorld>.IsInstanceCreated) return false;
            var gtm = BaseSingleton<BattleLogicWorld>.Instance?._GameTimeManager;
            return gtm != null && (int)gtm.WorldStateType == 1;
        }
        catch { return false; }
    }

    private static long CurrentWorldId()
    {
        try
        {
            return BaseSingleton<BattleLogicWorld>.IsInstanceCreated
                ? BaseSingleton<BattleLogicWorld>.Instance?.InstanceId ?? 0
                : 0;
        }
        catch { return 0; }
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
                "(function(){try{var f=document.getElementById('CoreUI0');if(!f||!f.contentWindow)return;" +
                "var w=f.contentWindow;if(!w.__PdlInstalled||typeof w." + func + "!=='function')return;" +
                "w." + func + "(" + args + ");}catch(e){}})()";
            web.ExecuteJavaScript(js, null);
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

    internal static IWebView GetWebView()
    {
        try
        {
            if (!BaseSingleton<ReduxUISystem>.IsInstanceCreated) return null;
            var rus = BaseSingleton<ReduxUISystem>.Instance;
            return rus?.GetWebUILayer()?.canvasWebViewPrefab?.WebView;
        }
        catch { return null; }
    }
}
