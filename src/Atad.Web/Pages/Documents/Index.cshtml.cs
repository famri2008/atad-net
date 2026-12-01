using Atad.Business.Services;
using Atad.Domain.Abstractions;
using Atad.Domain.Entities;
using Atad.Domain.Enums;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Documents;

public sealed class IndexModel(DocumentService documents) : AtadPage
{
    [FromQuery(Name = "type")] public DocumentType? Type { get; set; }
    [FromQuery(Name = "p")] public int P { get; set; } = 1;
    public PagedResult<Document>? Result { get; private set; }

    public async Task OnGetAsync() => Result = await documents.ListAsync(Type, new PageRequest(P, 50));
}
