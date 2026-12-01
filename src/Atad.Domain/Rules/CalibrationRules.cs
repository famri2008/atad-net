using Atad.Domain.Enums;

namespace Atad.Domain.Rules;

/// <summary>Pure calibration rules (ported from the reference calibration module).</summary>
public static class CalibrationRules
{
    public const int DefaultWarnDays = 30;
    public const int MaxExtensionDays = 180;
    public const int MinReasonLength = 5;

    public static CalibrationStatus Status(DateOnly? nextDue, CalibrationResult? lastResult, DateOnly today, int warnDays = DefaultWarnDays)
    {
        if (nextDue is null) return CalibrationStatus.NoRecord;
        if (lastResult == CalibrationResult.Fail) return CalibrationStatus.Failed;
        var days = nextDue.Value.DayNumber - today.DayNumber;
        if (days < 0) return CalibrationStatus.Overdue;
        return days <= warnDays ? CalibrationStatus.DueSoon : CalibrationStatus.Valid;
    }

    public static StatusBand Band(CalibrationStatus s) => s switch
    {
        CalibrationStatus.NoRecord or CalibrationStatus.Failed or CalibrationStatus.Overdue => StatusBand.Red,
        CalibrationStatus.DueSoon => StatusBand.Orange,
        _ => StatusBand.Green,
    };

    public static DateOnly NextDue(DateOnly calibratedOn, int months) => calibratedOn.AddMonths(months);
}
