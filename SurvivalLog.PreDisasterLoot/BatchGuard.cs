namespace SurvivalLog.PreDisasterLoot;

internal static class BatchGuard
{
    private static bool _active;
    private static bool _savedBatching;

    internal static void Enter(GameCore.HotUpdate.Battle.Logic.DropItemManager dim)
    {
        if (_active || dim == null) return;
        try
        {
            _savedBatching = dim._groundDockBatching;
            dim._groundDockBatching = true;
            _active = true;
        }
        catch { }
    }

    internal static void Exit(GameCore.HotUpdate.Battle.Logic.DropItemManager dim)
    {
        if (!_active) return;
        _active = false;
        try { if (dim != null) dim._groundDockBatching = _savedBatching; }
        catch { }
        try { dim?.PushGroundDock(); }
        catch { }
    }
}
