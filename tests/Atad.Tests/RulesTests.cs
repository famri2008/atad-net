using Atad.Domain.Entities;
using Atad.Domain.Enums;
using Atad.Domain.Rules;

namespace Atad.Tests;

public class ShelfLifeRulesTests
{
    [Theory]
    [InlineData("4", true)]
    [InlineData("X", true)]
    [InlineData("F", false)]
    [InlineData("0", false)]
    [InlineData(null, false)]
    public void TypeII_codes_are_numeric_1_to_9_or_X(string? code, bool expected)
        => Assert.Equal(expected, ShelfLifeRules.IsTypeII(code));

    [Theory]
    [InlineData(null, false, ShelfLifeStatus.NoDate, StatusBand.Gray)]
    [InlineData(-1, false, ShelfLifeStatus.Expired, StatusBand.Red)]
    [InlineData(-1, true, ShelfLifeStatus.TestDue, StatusBand.Red)]
    [InlineData(30, false, ShelfLifeStatus.Near, StatusBand.Orange)]
    [InlineData(400, false, ShelfLifeStatus.Valid, StatusBand.Green)]
    public void Status_and_band(int? daysLeft, bool typeII, ShelfLifeStatus status, StatusBand band)
    {
        var s = ShelfLifeRules.Status(daysLeft, typeII, 90);
        Assert.Equal(status, s);
        Assert.Equal(band, ShelfLifeRules.Band(s));
    }

    [Theory]
    [InlineData(-5, false, "H")]
    [InlineData(-5, true, "J")]
    [InlineData(60, false, "C")]
    [InlineData(150, false, "B")]
    [InlineData(500, false, "A")]
    public void Recommended_condition(int days, bool typeII, string expected)
        => Assert.Equal(expected, ShelfLifeRules.RecommendedCondition(days, typeII));

    [Fact]
    public void Expired_general_stock_is_blocked_but_ammunition_is_not()
    {
        var today = new DateOnly(2026, 11, 26);
        var general = new Item { Category = "GENERAL", ShelfLifeCode = "4" };
        var ammo = new Item { Category = "AMMO", SupplyClass = "V", ShelfLifeCode = "4" };
        Assert.True(ShelfLifeRules.BlocksIssue(general, today.AddDays(-1), today));
        Assert.False(ShelfLifeRules.BlocksIssue(general, today, today));
        Assert.False(ShelfLifeRules.BlocksIssue(ammo, today.AddDays(-1), today));
    }

    [Fact]
    public void Effective_expiry_falls_back_to_manufacture_plus_months()
        => Assert.Equal(new DateOnly(2027, 1, 15), ShelfLifeRules.EffectiveExpiry(null, new DateOnly(2026, 1, 15), 12));
}

public class CalibrationRulesTests
{
    private static readonly DateOnly Today = new(2026, 11, 26);

    [Theory]
    [InlineData(null, null, CalibrationStatus.NoRecord, StatusBand.Red)]
    [InlineData(-1, CalibrationResult.Pass, CalibrationStatus.Overdue, StatusBand.Red)]
    [InlineData(10, CalibrationResult.Pass, CalibrationStatus.DueSoon, StatusBand.Orange)]
    [InlineData(200, CalibrationResult.Pass, CalibrationStatus.Valid, StatusBand.Green)]
    [InlineData(200, CalibrationResult.Fail, CalibrationStatus.Failed, StatusBand.Red)]
    public void Status_and_band(int? dueInDays, CalibrationResult? result, CalibrationStatus status, StatusBand band)
    {
        var s = CalibrationRules.Status(dueInDays is { } d ? Today.AddDays(d) : null, result, Today);
        Assert.Equal(status, s);
        Assert.Equal(band, CalibrationRules.Band(s));
    }

    [Fact]
    public void Next_due_adds_interval_months()
        => Assert.Equal(new DateOnly(2027, 11, 25), CalibrationRules.NextDue(new DateOnly(2026, 11, 25), 12));
}

public class DocumentRulesTests
{
    [Theory]
    [InlineData(true, false, false, "D4S")]
    [InlineData(false, true, false, "D6T")]
    [InlineData(false, false, true, "D6Z")]
    [InlineData(false, false, false, "D4Z")]
    public void Receipt_document_identifier_codes(bool po, bool req, bool notDueIn, string dic)
        => Assert.Equal(dic, DocumentRules.ReceiptDic(po, req, notDueIn));

    [Fact]
    public void Adjustment_dic_depends_on_sign()
    {
        Assert.Equal("D9B", DocumentRules.Dic(DocumentType.Adjust, -1));
        Assert.Equal("D8B", DocumentRules.Dic(DocumentType.Adjust, 1));
        Assert.Equal("D7A", DocumentRules.Dic(DocumentType.Issue));
    }

    [Fact]
    public void Numbers_use_julian_date()
        => Assert.Equal("ISS-6330-0007", DocumentRules.Number("ISS", new DateOnly(2026, 11, 26), 7));

    [Theory]
    [InlineData("A", true)]
    [InlineData("D", false)]
    [InlineData("H", false)]
    public void Only_serviceable_conditions_are_issuable(string cond, bool ok)
        => Assert.Equal(ok, DocumentRules.IsIssuable(cond));
}
