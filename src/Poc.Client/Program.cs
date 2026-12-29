using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Identity.Client;

var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false)
    .AddJsonFile("appsettings.local.json", optional: true)
    .Build();

var tenantId = config["Client:TenantId"]!;
var clientId = config["Client:ClientId"]!;
var redirectUri = config["Client:RedirectUri"]!;
var scopes = config.GetSection("Client:Scopes").Get<string[]>()!;
var apiBase = new Uri(config["MiddleApi:BaseUrl"]!);

// Public client: ingen hemlighet. MSAL använder Authorization Code + PKCE automatiskt
// när AcquireTokenInteractive öppnar systemwebbläsaren.
var pca = PublicClientApplicationBuilder
    .Create(clientId)
    .WithAuthority(AzureCloudInstance.AzurePublic, tenantId)
    .WithRedirectUri(redirectUri)
    .WithLogging((level, message, _) => { if (level <= LogLevel.Warning) Console.WriteLine($"[MSAL {level}] {message}"); },
        LogLevel.Warning, enablePiiLogging: false)
    .Build();

using var http = new HttpClient { BaseAddress = apiBase };

while (true)
{
    Console.WriteLine();
    Console.WriteLine("=== Entra PKCE + App Roles + OBO POC ===");
    Console.WriteLine("1) Logga in / hämta token (PKCE)");
    Console.WriteLine("2) Visa claims i access token");
    Console.WriteLine("3) GET  /api/whoami          (kräver scope)");
    Console.WriteLine("4) GET  /api/reader          (kräver Middle.Reader)");
    Console.WriteLine("5) POST /api/writer          (kräver Middle.Writer)");
    Console.WriteLine("6) GET  /api/downstream      (OBO -> Downstream.Reader)");
    Console.WriteLine("7) POST /api/downstream-write (OBO -> Downstream.Writer)");
    Console.WriteLine("8) Anropa utan token         (förvänta 401)");
    Console.WriteLine("9) Logga ut (rensa token cache)");
    Console.WriteLine("10) GET  /api/notes          (Middle.Reader, Cosmos via managed identity)");
    Console.WriteLine("11) POST /api/notes          (Middle.Writer, Cosmos via managed identity)");
    Console.WriteLine("0) Avsluta");
    Console.Write("> ");

    var choice = Console.ReadLine()?.Trim();
    try
    {
        switch (choice)
        {
            case "1": PrintClaims(await GetTokenAsync(forceInteractive: true)); break;
            case "2": PrintClaims(await GetTokenAsync()); break;
            case "3": await CallAsync(HttpMethod.Get, "api/whoami"); break;
            case "4": await CallAsync(HttpMethod.Get, "api/reader"); break;
            case "5": await CallAsync(HttpMethod.Post, "api/writer"); break;
            case "6": await CallAsync(HttpMethod.Get, "api/downstream"); break;
            case "7": await CallAsync(HttpMethod.Post, "api/downstream-write"); break;
            case "8": await CallAsync(HttpMethod.Get, "api/whoami", withToken: false); break;
            case "9":
                foreach (var acc in await pca.GetAccountsAsync()) await pca.RemoveAsync(acc);
                Console.WriteLine("Utloggad lokalt (token cache rensad).");
                break;
            case "10": await CallAsync(HttpMethod.Get, "api/notes"); break;
            case "11":
                Console.Write("Text: ");
                await CallAsync(HttpMethod.Post, "api/notes", body: new { text = Console.ReadLine() });
                break;
            case "0": return;
        }
    }
    catch (MsalException ex)
    {
        Console.WriteLine($"MSAL-fel: {ex.ErrorCode}: {ex.Message}");
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"HTTP-fel: {ex.Message} (kör Middle API på {apiBase}?)");
    }
}

async Task<string> GetTokenAsync(bool forceInteractive = false)
{
    var account = (await pca.GetAccountsAsync()).FirstOrDefault();

    if (!forceInteractive && account is not null)
    {
        try
        {
            // Försök först tyst: cachad token eller förnyelse via refresh token.
            return (await pca.AcquireTokenSilent(scopes, account).ExecuteAsync()).AccessToken;
        }
        catch (MsalUiRequiredException)
        {
            // Faller igenom till interaktiv inloggning (t.ex. consent eller MFA krävs).
        }
    }

    var result = await pca.AcquireTokenInteractive(scopes)
        .WithAccount(account)
        .WithPrompt(forceInteractive ? Prompt.SelectAccount : Prompt.NoPrompt)
        .ExecuteAsync();

    Console.WriteLine($"Inloggad som {result.Account.Username}, token giltig till {result.ExpiresOn.LocalDateTime}");
    return result.AccessToken;
}

async Task CallAsync(HttpMethod method, string path, bool withToken = true, object? body = null)
{
    using var request = new HttpRequestMessage(method, path);
    if (body is not null)
        request.Content = JsonContent.Create(body);
    if (withToken)
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetTokenAsync());

    using var response = await http.SendAsync(request);
    var responseBody = await response.Content.ReadAsStringAsync();

    Console.WriteLine($"{(int)response.StatusCode} {response.StatusCode}");
    if (response.Headers.WwwAuthenticate.Count > 0)
        Console.WriteLine($"WWW-Authenticate: {response.Headers.WwwAuthenticate}");
    Console.WriteLine(Pretty(responseBody));
}

static void PrintClaims(string jwt)
{
    // Endast för lärande: avkodar payload utan att validera signaturen (det gör API:et).
    var payload = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
    payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
    var json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
    Console.WriteLine(Pretty(json));
    Console.WriteLine("Tips: klistra in hela token på https://jwt.ms för att se den grafiskt.");
}

static string Pretty(string body)
{
    if (string.IsNullOrWhiteSpace(body)) return "(tom body)";
    try
    {
        using var doc = JsonDocument.Parse(body);
        return JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions { WriteIndented = true });
    }
    catch (JsonException) { return body; }
}
