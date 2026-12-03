using WarbandDateTimeTests.Runner;
using SandBox;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AdvancedStartOptions;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace WarbandDateTimeTests.Driver;

/// <summary>
/// Main-menu level driving (TESTING §3.5, §3.7, §3.8): wait for the menu, start a new sandbox campaign, end the
/// game, quit. Games are only ever started from the tick, never from OnInitialState (KT/KitTestSubModule.cs).
/// </summary>
internal static class MenuDriver
{
    /// <summary>Seconds to let the menu settle after OnInitialState before starting a game (unverified need).</summary>
    public const double MenuSettleSeconds = 3;

    /// <summary>The splash video plays before the first menu; kit-test measured 25-64 s after module load.</summary>
    public const double FirstMenuTimeoutSeconds = 300;

    public const double EndGameTimeoutSeconds = 180;

    public static IEnumerable<Step> WaitForMenu(RunContext ctx)
    {
        yield return new Step("wait_at_menu", () => ctx.AtMenu ? StepResult.Done : StepResult.Continue,
            FirstMenuTimeoutSeconds);
        yield return Settle();
    }

    /// <summary>
    /// New sandbox campaign (TESTING §3.5): MBGameManager.StartNewGame (MBGameManager.cs:46-52) with
    /// SandBoxGameManager(CampaignCreatorDelegate) (SandBoxGameManager.cs:39) and
    /// Campaign(CampaignGameMode, AdvancedStartOptionsData) (Campaign.cs:563). The options must not be null
    /// (CampaignOptions.cs:223-228). No seed yet: its category id is unverified (TESTING §3.5).
    /// </summary>
    public static IEnumerable<Step> StartNewCampaign(RunContext ctx)
    {
        yield return new Step("require_menu", () =>
            ctx.AtMenu && Game.Current == null ? StepResult.Done : StepResult.Continue, EndGameTimeoutSeconds);
        yield return Step.Once("start_new_game", () =>
        {
            ctx.AtMenu = false;
            bool fast = ctx.Job.Get("acceleration", "default").Equals("fast", StringComparison.OrdinalIgnoreCase);
            MBGameManager.StartNewGame(new SandBoxGameManager(() =>
            {
                var campaign = new Campaign(CampaignGameMode.Campaign, new AdvancedStartOptionsData());
                // The option screen normally sets this (CampaignOptions.cs:234). It must be set before
                // CampaignTime.Initialize reads the time model (Campaign.cs:1297), so it is set on the new object.
                if (fast)
                    campaign.Options.AccelerationMode = GameAccelerationMode.Fast;
                return campaign;
            }));
            ctx.Stage("new_campaign_requested", ("acceleration", fast ? "fast" : "default"));
        });
    }

    /// <summary>
    /// Loads a named save from the main menu (TESTING §3.5 "Load a named save"): MBSaveLoad.LoadSaveGameData
    /// (Core/MBSaveLoad.cs:107-118, null on failure), MBSaveLoad.OnStartGame (:232-235) and
    /// MBGameManager.StartNewGame(new SandBoxGameManager(LoadResult)) (SandBoxGameManager.cs:45-49). When loading
    /// finishes, SandBoxGameManager.OnLoadFinished pushes MapState, raises OnGameLoadFinished and sets IsLoaded
    /// (:132-158). SandBoxSaveHelper.TryLoadSave is avoided: it can open modal dialogs (SandBoxSaveHelper.cs:45-135).
    /// </summary>
    public static IEnumerable<Step> LoadSavedGame(RunContext ctx, string saveName)
    {
        yield return new Step("require_menu", () =>
            ctx.AtMenu && Game.Current == null ? StepResult.Done : StepResult.Continue, EndGameTimeoutSeconds);
        yield return Step.Once("load_save", () =>
        {
            TaleWorlds.SaveSystem.Load.LoadResult? result = MBSaveLoad.LoadSaveGameData(saveName)
                ?? throw new InvalidOperationException($"MBSaveLoad.LoadSaveGameData(\"{saveName}\") returned null");
            MBSaveLoad.OnStartGame(result);
            ctx.AtMenu = false;
            MBGameManager.StartNewGame(new SandBoxGameManager(result));
            ctx.Stage("load_requested", ("save", saveName));
        });
        yield return new Step("wait_loaded", () =>
        {
            if (!CreationDriver.IsCampaignReady())
                return StepResult.Continue;
            ctx.Stage("save_loaded", ("save", saveName), ("main_hero", TaleWorlds.CampaignSystem.Hero.MainHero.StringId));
            return StepResult.Done;
        }, CreationDriver.LoadTimeoutSeconds);
        yield return Settle();
    }

    /// <summary>
    /// MBGameManager.EndGame (MBGameManager.cs:166-190) is async void: it waits for IsLoaded, then ends the mission
    /// or cleans the states. OnInitialState fires again when the menu is root (Module.cs:452-462), which sets
    /// AtMenu.
    /// </summary>
    public static IEnumerable<Step> EndGameAndWaitForMenu(RunContext ctx)
    {
        yield return Step.Once("end_game", () =>
        {
            if (Game.Current == null)
            {
                ctx.AtMenu = true;
                return;
            }
            ctx.AtMenu = false;
            MBGameManager.EndGame();
        });
        yield return new Step("wait_at_menu", () => ctx.AtMenu ? StepResult.Done : StepResult.Continue,
            EndGameTimeoutSeconds);
        yield return Settle();
    }

    /// <summary>
    /// Utilities.QuitGame (Utilities.cs:421-424), as kit-test does. From the menu only; when a game is still
    /// running (teardown failed) it is called anyway and the runner script's timeout is the backstop.
    /// </summary>
    public static IEnumerable<Step> Quit(RunContext ctx)
    {
        yield return Step.Once("quit_game", () =>
        {
            ctx.Stage("quit_requested", ("game_running", Game.Current != null));
            TaleWorlds.Engine.Utilities.QuitGame();
        });
    }

    private static Step Settle()
    {
        bool waited = false;
        return new Step("settle", () =>
        {
            if (waited)
                return StepResult.Done;
            waited = true;
            return StepResult.Wait(MenuSettleSeconds);
        });
    }
}
