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

        if (Enabled.Value)
        {
            if (!ClassInjector.IsTypeRegisteredInIl2Cpp<PdlRunner>())
                ClassInjector.RegisterTypeInIl2Cpp<PdlRunner>();
            var go = new GameObject("PreDisasterLoot.Runner");
            Object.DontDestroyOnLoad(go);
            PdlRunner.Init(go.AddComponent<PdlRunner>());
            Injector.Install();
        }
        Log.LogInfo("[PdlLoot] loaded（Enabled=" + Enabled.Value + "）");
        WelcomeTip.Install(Log);
    }
}

internal sealed class PdlRunner : MonoBehaviour
{
    public PdlRunner(IntPtr ptr) : base(ptr) { }
    public PdlRunner() { }

    private static PdlRunner _instance;

    internal static void Init(PdlRunner runner)
    {
        _instance = runner;
        if (runner != null) runner.enabled = false;
    }

    internal static void Wake()
    {
        try
        {
            if (_instance != null) _instance.enabled = true;
        }
        catch { }
    }

    private void Update()
    {
        enabled = false;
        Injector.FlushSync();
        LootEngine.Pump();
    }
}
