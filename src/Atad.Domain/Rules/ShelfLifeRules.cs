using Atad.Domain.Entities;
using Atad.Domain.Enums;

namespace Atad.Domain.Rules;

/// <summary>Pure shelf-life rules (ported from the reference shelf-life module). Ammunition is excluded: it has its own surveillance programme.</summary>
public static class ShelfLifeRules
{
    /// <summary>Type II codes (extendible) are 1–9 and X; everything else with months is Type I; "0" = non-deteriorative.</summary>
    public static bool IsTypeII(string? code) => code is { Length: 1 } && (char.IsDigit(code[0]) && code[0] != '0' || code[0] == 'X');

    public static bool IsShelfLife(Item item) => !string.IsNullOrEmpty(item.ShelfLifeCode) && item.ShelfLifeCode != "0";

    /// <summary>Expiry is taken as recorded, otherwise computed from manufacture date + shelf-life months.</summary>
    public static DateOnly? EffectiveExpiry(DateOnly? expiry, DateOnly? manufacturedOn, int? months)
        => expiry ?? (manufacturedOn is { } m && months is > 0 ? m.AddMonths(months.Value) : null);

    public static ShelfLifeStatus Status(int? daysLeft, bool typeII, int withinDays)
    {
        if (daysLeft is null) return ShelfLifeStatus.NoDate;
        if (daysLeft < 0) return typeII ? ShelfLifeStatus.TestDue : ShelfLifeStatus.Expired;
        return daysLeft <= withinDays ? ShelfLifeStatus.Near : ShelfLifeStatus.Valid;
    }

    public static StatusBand Band(ShelfLifeStatus s) => s switch
    {
        ShelfLifeStatus.Expired or ShelfLifeStatus.TestDue => StatusBand.Red,
        ShelfLifeStatus.Near => StatusBand.Orange,
        ShelfLifeStatus.Valid => StatusBand.Green,
        _ => StatusBand.Gray,
    };

    /// <summary>Recommended supply condition: H/J when expired (J for Type II pending test), C ≤ cDays, B ≤ bDays, else A.</summary>
    public static string RecommendedCondition(int? daysLeft, bool typeII, int bDays = 180, int cDays = 90)
    {
        if (daysLeft is null) return "A";
        if (daysLeft < 0) return typeII ? "J" : "H";
        if (daysLeft <= cDays) return "C";
        return daysLeft <= bDays ? "B" : "A";
    }

    /// <summary>Expired, non-ammunition shelf-life stock must not be issued.</summary>
    public static bool BlocksIssue(Item item, DateOnly? effectiveExpiry, DateOnly today)
        => !item.IsAmmunition && IsShelfLife(item) && effectiveExpiry is { } e && e < today;
}
