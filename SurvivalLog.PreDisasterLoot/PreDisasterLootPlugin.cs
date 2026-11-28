using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using SurvivalLog.ModShared;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SurvivalLog.PreDisasterLoot;

[BepInPlugin(Guid, Name, Version)]
public sealed class PreDisasterLootPlugin : BasePlugin
{
    public const string Guid = "com.local.survivallog.predisasterloot";
    public const string Name = "PreDisasterLoot";
    public const string Version = "1.0.0";

    internal static new ManualLogSource Log;
    internal static ConfigEntry<bool> Enabled;
    internal static ConfigEntry<bool> Verbose;

    public override void Load()
    {
        Log = base.Log;
        Enabled = Config.Bind("General", "Enabled", true, "灾前一键拾取总开关（关闭=不注入不执行；对已在档对局下次启动生效）。");
        Verbose = Config.Bind("Debug", "Verbose", false, "扫描与执行明细日志。");

        if (!ClassInjector.IsTypeRegisteredInIl2Cpp<PdlTicker>())
            ClassInjector.RegisterTypeInIl2Cpp<PdlTicker>();
        var go = new GameObject("PreDisasterLoot.Ticker");
        Object.DontDestroyOnLoad(go);
        go.AddComponent<PdlTicker>();
        Log.LogInfo("[PdlLoot] loaded（Enabled=" + Enabled.Value + "）");
        WelcomeTip.Install(Log);
    }
}

internal sealed class PdlTicker : MonoBehaviour
{
    public PdlTicker(IntPtr ptr) : base(ptr) { }
    public PdlTicker() { }
    private float _check;
    private float _poll;
    private void Update()
    {
        LootEngine.Pump();
        _poll += Time.unscaledDeltaTime;
        if (_poll >= 0.1f)
        {
            _poll = 0f;
            Injector.PollRequest();
        }
        _check += Time.unscaledDeltaTime; if (_check < 2f) return; _check = 0f;
        Injector.Tick();
    }
}
