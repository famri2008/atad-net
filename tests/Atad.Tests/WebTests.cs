using System.Net;
using Atad.DataAccess;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atad.Tests;

[Collection("web")]
public class SecurityTests(AtadFactory f)
{
    [Fact]
    public async Task Anonymous_requests_are_redirected_to_login()
    {
        var r = await Browser.Create(f).Http.GetAsync("/Stock");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("/Account/Login", r.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task Security_headers_are_present()
    {
        var r = await Browser.Create(f).Http.GetAsync("/Account/Login");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("frame-ancestors 'none'", r.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("DENY", r.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("no-referrer", r.Headers.GetValues("Referrer-Policy").Single());
        Assert.False(r.Headers.Contains("Server"));
    }

    [Fact]
    public async Task Health_endpoint_is_anonymous_and_minimal()
    {
        var r = await Browser.Create(f).Http.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("{\"status\":\"Healthy\"}", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Post_without_antiforgery_token_is_rejected()
    {
        var r = await Browser.Create(f).Http.PostAsync("/Account/Login",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["UserName"] = "viewer", ["Password"] = AtadFactory.DemoPassword }));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Wrong_password_gives_generic_error_and_lockout_after_five()
    {
        var b = Browser.Create(f);
        for (var i = 0; i < 5; i++)
        {
            var r = await b.LoginAsync("cataloger", "wrong-password");
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        }
        var final = await b.LoginAsync("cataloger", AtadFactory.DemoPassword);
        Assert.Equal(HttpStatusCode.OK, final.StatusCode);   // still refused while locked out
        var unknown = await b.LoginAsync("no.such.user", "x");
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
    }

    [Fact]
    public async Task Viewer_is_denied_admin_pages_and_denial_is_audited()
    {
        var b = await Browser.SignedInAsync(f, "viewer");
        var r = await b.Http.GetAsync("/Admin/Users");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", r.Headers.Location!.PathAndQuery);
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AtadDbContext>();
        Assert.True(await db.AuditEntries.AnyAsync(a => a.Action == "AUTH.DENIED" && a.UserName == "viewer"));
    }

    [Fact]
    public async Task Bootstrap_admin_must_change_password_first()
    {
        var b = await Browser.SignedInAsync(f, "admin", AtadFactory.AdminPassword);
        var r = await b.Http.GetAsync("/Admin/Users");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/Account/ChangePassword", r.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Audit_trail_is_append_only_in_the_database()
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AtadDbContext>();
        await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM AuditEntries"));
        await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync("UPDATE AuditEntries SET UserName = 'x'"));
    }
}

[Collection("web")]
public class WorkflowTests(AtadFactory f)
{
    private const string Issue = "/Documents/Outbound?type=Issue&wh=1";

    private static (string, string)[] IssueForm(int itemId, int qty, int? balanceId = null, string? reason = null)
    {
        var l = new List<(string, string)> { ("type", "Issue"), ("Input.WarehouseId", "1"), ("Input.IssuedToUnitCode", "BN-11"),
            ("Rows[0].ItemId", itemId.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("Rows[0].Quantity", qty.ToString(System.Globalization.CultureInfo.InvariantCulture)) };
        if (balanceId is { } id) l.Add(("Rows[0].BalanceId", id.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        if (reason is not null) l.Add(("Input.FefoReason", reason));
        return l.ToArray();
    }

    private async Task<int> BalanceIdAsync(int wh, int item, Func<Atad.Domain.Entities.StockBalance, bool> pick)
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AtadDbContext>();
        return (await db.StockBalances.AsNoTracking().Where(b => b.WarehouseId == wh && b.ItemId == item).ToListAsync()).First(pick).Id;
    }

    [Fact]
    public async Task Receipt_requires_lot_for_lot_controlled_ammunition()
    {
        var b = await Browser.SignedInAsync(f, "asp.keeper");
        var r = await b.PostAsync("/Documents/Receipt", "/Documents/Receipt?wh=1", ("Input.WarehouseId", "1"),
            ("Rows[0].ItemId", "1"), ("Rows[0].LocationId", "1"), ("Rows[0].Condition", "A"), ("Rows[0].Quantity", "10"));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);   // form re-rendered with the validation message, nothing saved
        Assert.Contains("رقم الدفعة", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Unserviceable_lot_cannot_be_issued()
    {
        var b = await Browser.SignedInAsync(f, "asp.keeper");
        var cond = await BalanceIdAsync(1, 2, s => s.Condition == "D");
        var r = await b.PostAsync("/Documents/Outbound", Issue, IssueForm(2, 1, cond));
        Assert.NotEqual(HttpStatusCode.Redirect, r.StatusCode);
    }

    [Fact]
    public async Task Choosing_a_newer_lot_requires_a_fefo_reason()
    {
        var b = await Browser.SignedInAsync(f, "asp.keeper");
        var newer = await BalanceIdAsync(1, 1, s => s.Condition == "A" && s.Expiry > new DateOnly(2033, 1, 1));
        Assert.NotEqual(HttpStatusCode.Redirect, (await b.PostAsync("/Documents/Outbound", Issue, IssueForm(1, 1, newer))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await b.PostAsync("/Documents/Outbound", Issue, IssueForm(1, 1, newer, "Unit training request"))).StatusCode);
    }

    [Fact]
    public async Task Issue_is_fefo_and_creator_cannot_approve_own_document()
    {
        var keeper = await Browser.SignedInAsync(f, "depot.officer");
        var r = await keeper.PostAsync("/Documents/Outbound", Issue, IssueForm(1, 3));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var details = r.Headers.Location!.OriginalString;
        var self = await keeper.PostAsync(details + "&handler=Post", details);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);

        var approver = await Browser.SignedInAsync(f, "depot.inspector");
        var posted = await approver.PostAsync(details + "&handler=Post", details);
        Assert.Equal(HttpStatusCode.Redirect, posted.StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AtadDbContext>();
        var id = int.Parse(details.Split('=')[^1], System.Globalization.CultureInfo.InvariantCulture);
        var line = await db.DocumentLines.AsNoTracking().FirstAsync(l => l.DocumentId == id);
        var oldest = await db.StockBalances.AsNoTracking().Where(s => s.WarehouseId == 1 && s.ItemId == 1 && s.Condition == "A" && s.Quantity > 0)
            .OrderBy(s => s.Expiry).FirstAsync();
        Assert.Equal(oldest.LotNo, line.LotNo);
    }
}
