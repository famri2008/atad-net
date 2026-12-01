namespace Atad.Domain.Entities;

/// <summary>Catalogue item (NSN = FSC + NIIN) with ammunition, shelf-life and calibration attributes.</summary>
public class Item
{
    public int Id { get; set; }
    public string Fsc { get; set; } = "";               // 4-digit federal supply class
    public string Niin { get; set; } = "";              // 9-digit item identification number (unique)
    public string NameAr { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string UnitOfIssue { get; set; } = "EA";
    public decimal UnitPrice { get; set; }
    public string SupplyClass { get; set; } = "II";     // I..X; V = ammunition
    public string Category { get; set; } = "GENERAL";   // AMMO, GENERAL, POL, REPAIR_PART, MEDICAL, ...

    // Ammunition attributes
    public string? Dodic { get; set; }
    public string? HazardDivision { get; set; }          // e.g. 1.1, 1.4
    public string? CompatibilityGroup { get; set; }
    public string? UnNumber { get; set; }
    public double? NetExplosiveKg { get; set; }

    // Control attributes
    public string? Ciic { get; set; }                    // controlled inventory item code
    public string? Demil { get; set; }
    public string? ShelfLifeCode { get; set; }
    public int? ShelfLifeMonths { get; set; }
    public bool LotControlled { get; set; }
    public bool SerialControlled { get; set; }
    public string? Hmic { get; set; }
    public string? PartNumber { get; set; }
    public string? Cage { get; set; }

    // Calibration attributes
    public bool CalibrationRequired { get; set; }
    public int? CalibrationMonths { get; set; }          // 1..120
    public string? CalibrationStandard { get; set; }

    public bool Active { get; set; } = true;

    public string Nsn => Niin.Length == 9 ? $"{Fsc}-{Niin[..2]}-{Niin.Substring(2, 3)}-{Niin[5..]}" : $"{Fsc}-{Niin}";
    public bool IsAmmunition => Category == "AMMO" || SupplyClass == "V";
}

/// <summary>Shelf-life code reference table (35 codes: type 0 = non-deteriorative, I = fixed, II = extendible).</summary>
public class ShelfLifeCode
{
    public string Code { get; set; } = "";
    public string Type { get; set; } = "0";              // "0", "I", "II"
    public int? Months { get; set; }
    public string? Receipt85 { get; set; }               // minimum remaining life at receipt (85% rule)
}
