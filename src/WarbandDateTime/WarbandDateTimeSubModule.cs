using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using Debug = TaleWorlds.Library.Debug;

namespace WarbandDateTime;

/// <summary>
/// Prototype (docs/RESEARCH.md section 20): the long year and the save conversion only. No date text and no API yet.
/// </summary>
public sealed class WarbandDateTimeSubModule : MBSubModuleBase
{
    protected override void OnSubModuleLoad()
    {
        base.OnSubModuleLoad();
        DateTimeConfigLoader.Load();
        foreach (string warning in DateTimeConfigLoader.Warnings)
            Debug.Print($"{BirthdayStore.LogPrefix} config: {warning}");
        BirthdayStore.Apply();
        DatePatches.Apply();
        AbsoluteYearPatches.Apply();
    }

    /// <summary>
    /// Models added here are in effect when CampaignTime.Initialize reads the units (Campaign.cs:1294-1297); the
    /// last model added wins (CampaignGameStarter.cs:56-76). Runs for new and loaded campaigns alike.
    /// </summary>
    protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
    {
        base.OnGameStart(game, gameStarterObject);
        if (gameStarterObject is not CampaignGameStarter starter)
            return;

        DateTimeConfig config = DateTimeConfigLoader.Current;
        if (!config.UsesLongYear)
        {
            Debug.Print($"{BirthdayStore.LogPrefix} mode {config.Mode}, longYear {config.LongYear}: vanilla year length");
            return;
        }
        // Without the save conversion a longer year would change every hero's age, so it is refused.
        if (!BirthdayStore.Ready)
        {
            Debug.Print($"{BirthdayStore.LogPrefix} long year refused, the save conversion is not available: {BirthdayStore.Problem}");
            return;
        }
        starter.AddModel<CampaignTimeModel>(new LongYearTimeModel(config));
    }
}
