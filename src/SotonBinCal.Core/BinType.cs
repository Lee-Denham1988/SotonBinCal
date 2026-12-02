namespace SotonBinCal.Core;

/// <summary>Collection streams used by Southampton City Council.</summary>
public enum BinType
{
    Household,
    Recycling,
    Glass,
    Food,
    Garden,
    Unknown,
}

public static class BinTypeInfo
{
    /// <summary>Maps the ICS SUMMARY (HOUSEHOLD, RECYCLING, GLASS, FOOD, GARDEN) to a <see cref="BinType"/>.</summary>
    public static BinType FromSummary(string? summary) => summary?.Trim().ToUpperInvariant() switch
    {
        "HOUSEHOLD" or "GENERAL" or "GENERAL WASTE" or "RESIDUAL" => BinType.Household,
        "RECYCLING" => BinType.Recycling,
        "GLASS" => BinType.Glass,
        "FOOD" or "FOOD WASTE" => BinType.Food,
        "GARDEN" or "GARDEN WASTE" => BinType.Garden,
        _ => BinType.Unknown,
    };

    public static string DisplayName(this BinType type) => type switch
    {
        BinType.Household => "General waste",
        BinType.Recycling => "Recycling",
        BinType.Glass => "Glass",
        BinType.Food => "Food waste",
        BinType.Garden => "Garden waste",
        _ => "Other",
    };

    public static string Emoji(this BinType type) => type switch
    {
        BinType.Household => "🗑️",
        BinType.Recycling => "♻️",
        BinType.Glass => "🍾",
        BinType.Food => "🍎",
        BinType.Garden => "🌿",
        _ => "📦",
    };

    /// <summary>Accent colour (#RRGGBB) used for chips and the tray icon.</summary>
    public static string ColorHex(this BinType type) => type switch
    {
        BinType.Household => "#4A4A4A",
        BinType.Recycling => "#1F6FC5",
        BinType.Glass => "#7A4FBF",
        BinType.Food => "#C0661E",
        BinType.Garden => "#2E8B3D",
        _ => "#777777",
    };

    /// <summary>Order used when listing bins for a day (big bins first).</summary>
    public static int SortOrder(this BinType type) => type switch
    {
        BinType.Household => 0,
        BinType.Recycling => 1,
        BinType.Garden => 2,
        BinType.Glass => 3,
        BinType.Food => 4,
        _ => 9,
    };
}
