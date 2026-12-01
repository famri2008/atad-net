using Atad.Business.Services;
using Atad.Domain.Abstractions;
using Atad.Domain.Entities;
using Atad.Domain.Enums;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Documents;

public sealed class OutboundRow
{
    public int ItemId { get; set; }
    public decimal? Quantity { get; set; }
    public int? BalanceId { get; set; }
}

[Authorize(Policy = PermissionPolicyProvider.Prefix + Atad.Domain.Security.Permissions.DocCreate)]
public sealed class OutboundModel(DocumentService documents, OrganizationService org) : AtadPage
{
    [BindProperty(SupportsGet = true)] public DocumentType Type { get; set; } = DocumentType.Issue;
    [BindProperty] public IssueInput Input { get; set; } = new();
    [BindProperty] public List<OutboundRow> Rows { get; set; } = new();
    public IReadOnlyList<Warehouse> Warehouses { get; private set; } = [];
    public IReadOnlyList<Warehouse> AllWarehouses { get; private set; } = [];
    public IReadOnlyList<Unit> Units { get; private set; } = [];
    public Dictionary<Item, List<LotOption>> Lots { get; } = new();

    public string ErrText(string code) => Err(code);

    public async Task OnGetAsync(int? wh)
    {
        Input.WarehouseId = wh ?? 0;
        await LoadAsync();
    }

    public Task<IActionResult> OnPostAsync()
    {
        ModelState.Remove("Input.Lines");
        return Run(async () =>
        {
            Input.Lines = Rows.Where(r => r.ItemId > 0).Select(r => new IssueLineInput { ItemId = r.ItemId, Quantity = r.Quantity ?? 0, BalanceId = r.BalanceId }).ToList();
            var d = Type == DocumentType.Transfer ? await documents.CreateTransferAsync(Input) : await documents.CreateIssueAsync(Input);
            Flash = L["Draft saved."] + " " + d.Number;
            return RedirectToPage("/Documents/Details", new { id = d.Id });
        }, LoadAsync);
    }

    private async Task LoadAsync()
    {
        if (Type is not (DocumentType.Issue or DocumentType.Transfer)) Type = DocumentType.Issue;
        Warehouses = await org.VisibleWarehousesAsync();
        AllWarehouses = await org.AllWarehousesAsync();
        Units = await org.AllUnitsAsync();
        if (Input.WarehouseId == 0 && Warehouses.Count == 1) Input.WarehouseId = Warehouses[0].Id;
        if (Input.WarehouseId > 0 && Warehouses.Any(w => w.Id == Input.WarehouseId))
        {
            var stock = await documents.StockAsync(Input.WarehouseId, null, new PageRequest(1, 500));
            foreach (var item in stock.Rows.Where(b => b.Item is not null && b.Quantity > 0).Select(b => b.Item!).DistinctBy(i => i.Id).OrderBy(i => i.Nsn))
                Lots[item] = await documents.LotOptionsAsync(Input.WarehouseId, item.Id);
        }
        while (Rows.Count < 5) Rows.Add(new OutboundRow());
    }
}
