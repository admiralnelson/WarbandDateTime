using System.Text;

namespace WarbandDateTime.Time;

/// <summary>Game-free parts of the fast-forward scaling (docs/RESEARCH.md section 25).</summary>
internal static class FastForwardMath
{
    /// <summary>Campaign.SpeedUpMultiplier of the unmodded game (Campaign.cs:377).</summary>
    public const float VanillaMultiplier = 4f;

    /// <summary>
    /// The multiplier that makes a calendar year pass in the same real time at fast-forward as a vanilla year does:
    /// vanilla 4 times the factor by which the year is longer, limited to <paramref name="cap"/>.
    /// </summary>
    public static float Target(int vanillaDaysInYear, int daysInYear, float cap)
    {
        if (vanillaDaysInYear <= 0 || daysInYear <= vanillaDaysInYear)
            return VanillaMultiplier;
        float scaled = VanillaMultiplier * daysInYear / vanillaDaysInYear;
        return Math.Max(VanillaMultiplier, Math.Min(scaled, cap));
    }

    /// <summary>
    /// True when a .NET assembly image names the setter of Campaign.SpeedUpMultiplier: as a member reference
    /// (UTF-8 in the string heap, how compiled code calls it) or as a string literal (UTF-16 in the user-string
    /// heap, how reflection or Harmony's AccessTools would name it). Reading the property does not match.
    /// </summary>
    public static bool WritesSpeedUpMultiplier(byte[] image)
        => Contains(image, Encoding.ASCII.GetBytes("set_SpeedUpMultiplier"))
           || Contains(image, Encoding.Unicode.GetBytes("SpeedUpMultiplier"));

    public static bool Contains(byte[] haystack, byte[] needle)
    {
        if (needle.Length == 0 || haystack.Length < needle.Length)
            return false;
        int last = haystack.Length - needle.Length;
        byte first = needle[0];
        for (int i = 0; i <= last; i++)
        {
            if (haystack[i] != first)
                continue;
            int j = 1;
            while (j < needle.Length && haystack[i + j] == needle[j])
                j++;
            if (j == needle.Length)
                return true;
        }
        return false;
    }
}
