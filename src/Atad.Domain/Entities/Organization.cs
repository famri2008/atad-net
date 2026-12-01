namespace Atad.Domain.Entities;

/// <summary>Organizational unit in the formation tree (command → depot/brigade → battalion → company).</summary>
public class Unit
{
    public int Id { get; set; }
    public string Code { get; set; } = "";          // e.g. BN-11 — units are shown by code, never by person names
    public string NameAr { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string Echelon { get; set; } = "";       // COMMAND, DEPOT, BRIGADE, BATTALION, COMPANY, ...
    public int? ParentId { get; set; }
    public Unit? Parent { get; set; }
    public string? Dodaac { get; set; }             // activity address code (kept for catalogue interoperability)
    public string? Uic { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>Storage activity owned by a unit (main depot, battalion supply point, company arms room...).</summary>
public class Warehouse
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string NameAr { get; set; } = "";
    public string NameEn { get; set; } = "";
    public int UnitId { get; set; }
    public Unit? Unit { get; set; }
    public string Level { get; set; } = "MAIN";     // MAIN / BN / SUB
    public string Kind { get; set; } = "MIXED";     // AMMO / GENERAL / MIXED
    public int? SupplierWarehouseId { get; set; }   // normal source of supply for requisitions
    public Warehouse? SupplierWarehouse { get; set; }
    public string? Dodaac { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>Bin / igloo / shelf inside a warehouse.</summary>
public class Location
{
    public int Id { get; set; }
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public string Code { get; set; } = "";
    public string Type { get; set; } = "BIN";       // IGLOO, MAGAZINE, RACK, BIN, ...
    public double? MaxNetExplosiveKg { get; set; }  // explosive weight limit (ammunition locations)
    public string? AllowedHazardDivisions { get; set; }
    public string? SecurityLevel { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>Data-scope grant: a user may act on a unit (and optionally all its descendants).</summary>
public class UnitGrant
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int UnitId { get; set; }
    public Unit? Unit { get; set; }
    public bool IncludeChildren { get; set; } = true;
}
