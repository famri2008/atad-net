using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Atad.Tests;

/// <summary>Runs the real application (Kestrel-less TestServer) on an isolated, freshly seeded SQLite data directory.</summary>
public sealed class AtadFactory : WebApplicationFactory<Program>
{
    public const string DemoPassword = "Demo!Test-Pass-2026";
    public const string AdminPassword = "Admin!Test-Pass-2026";
    public string DataDir { get; } = Path.Combine(Path.GetTempPath(), "atad-tests-" + Guid.NewGuid().ToString("N"));

    public AtadFactory()
    {
        // Read by Program before the host is built, so they are supplied as process environment variables.
        Environment.SetEnvironmentVariable("ATAD_Storage__DataDirectory", DataDir);
        Environment.SetEnvironmentVariable("ATAD_Seed__DemoData", "true");
        Environment.SetEnvironmentVariable("ATAD_Seed__DemoPassword", DemoPassword);
        Environment.SetEnvironmentVariable("ATAD_Seed__AdminPassword", AdminPassword);
        Environment.SetEnvironmentVariable("ATAD_Security__LoginAttemptsPerMinute", "1000");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseEnvironment("Testing");

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { Directory.Delete(DataDir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

/// <summary>Cookie-aware browser-like client with antiforgery support.</summary>
public sealed partial class Browser(HttpClient http)
{
    public HttpClient Http { get; } = http;

    public static Browser Create(AtadFactory f) => new(f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true }));

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenRx();

    public async Task<string> TokenAsync(string page)
    {
        var html = await Http.GetStringAsync(page);
        var m = TokenRx().Match(html);
        Assert.True(m.Success, "no antiforgery token on " + page);
        return m.Groups[1].Value;
    }

    public async Task<HttpResponseMessage> PostAsync(string url, string tokenPage, params (string Key, string Value)[] fields)
    {
        var token = await TokenAsync(tokenPage);
        var form = fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value)).Append(new("__RequestVerificationToken", token));
        return await Http.PostAsync(url, new FormUrlEncodedContent(form));
    }

    public async Task<HttpResponseMessage> LoginAsync(string user, string password)
        => await PostAsync("/Account/Login", "/Account/Login", ("UserName", user), ("Password", password));

    public static async Task<Browser> SignedInAsync(AtadFactory f, string user, string? password = null)
    {
        var b = Create(f);
        var r = await b.LoginAsync(user, password ?? AtadFactory.DemoPassword);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        return b;
    }
}

[CollectionDefinition("web")]
public sealed class WebCollection : ICollectionFixture<AtadFactory>;
