using System.Linq.Expressions;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameComponents;

namespace WarbandDateTime.Time;

/// <summary>
/// Access to the parts of the campaign clock that are not public: the tick count inside a CampaignTime
/// (CampaignTime.cs:56, 195) and Campaign.MapTimeTracker (Campaign.cs:360, MapTimeTracker.cs:14).
/// </summary>
internal static class GameClock
{
    private static readonly Func<CampaignTime, long> TicksOfTime;
    private static readonly Func<long, CampaignTime> TimeOfTicks;
    private static readonly PropertyInfo? TrackerProperty;
    private static PropertyInfo? _trackerTicks;

    /// <summary>Null when everything was found; otherwise what is missing.</summary>
    public static string? Problem { get; }

    static GameClock()
    {
        TicksOfTime = _ => 0L;
        TimeOfTicks = _ => CampaignTime.Zero;
        try
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo field = typeof(CampaignTime).GetField("_numTicks", any)
                              ?? throw new MissingFieldException("CampaignTime._numTicks");
            ConstructorInfo ctor = typeof(CampaignTime).GetConstructor(any, null, new[] { typeof(long) }, null)
                                   ?? throw new MissingMethodException("CampaignTime(long)");
            TrackerProperty = typeof(Campaign).GetProperty("MapTimeTracker", any)
                              ?? throw new MissingMemberException("Campaign.MapTimeTracker");

            ParameterExpression time = Expression.Parameter(typeof(CampaignTime), "time");
            TicksOfTime = Expression.Lambda<Func<CampaignTime, long>>(Expression.Field(time, field), time).Compile();
            ParameterExpression ticks = Expression.Parameter(typeof(long), "ticks");
            TimeOfTicks = Expression.Lambda<Func<long, CampaignTime>>(Expression.New(ctor, ticks), ticks).Compile();
        }
        catch (Exception ex)
        {
            Problem = ex.Message;
        }
    }

    public static long Ticks(CampaignTime time) => TicksOfTime(time);

    public static CampaignTime Time(long ticks) => TimeOfTicks(ticks);

    /// <summary>
    /// The current tick of the campaign, or null when there is no clock yet. A new campaign creates its clock after
    /// CampaignTime.Initialize (Campaign.cs:1297-1302); a loaded one has it from the save.
    /// </summary>
    public static long? NowTicks(Campaign? campaign)
    {
        if (campaign == null || TrackerProperty == null)
            return null;
        object? tracker = TrackerProperty.GetValue(campaign);
        if (tracker == null)
            return null;
        _trackerTicks ??= tracker.GetType().GetProperty("NumTicks",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return _trackerTicks == null ? null : (long)_trackerTicks.GetValue(tracker);
    }

    /// <summary>Days in a year of the unmodded game for the current campaign (84, or 24 in Fast mode).</summary>
    public static int VanillaDaysInYear()
    {
        var vanilla = new DefaultCampaignTimeModel();
        return vanilla.DaysInWeek * vanilla.WeeksInSeason * vanilla.SeasonsInYear;
    }

    /// <summary>Days in a week of the unmodded game for the current campaign (7, or 3 in Fast mode).</summary>
    public static int VanillaDaysInWeek() => new DefaultCampaignTimeModel().DaysInWeek;

    /// <summary>Weeks in a season of the unmodded game for the current campaign (3, or 2 in Fast mode).</summary>
    public static int VanillaWeeksInSeason() => new DefaultCampaignTimeModel().WeeksInSeason;
}
