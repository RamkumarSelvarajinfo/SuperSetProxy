using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace SuperSetProxy.Controllers;

[ApiController]
[Route("api/embed")]
public class EmbedController : ControllerBase
{
    private const string SupersetBaseUrl = "http://localhost:8088";
    private const string SupersetUsername = "admin";
    private const string SupersetPassword = "admin";

    [HttpPost("dashboard/{dashboardId}")]
    public async Task<IActionResult> GetEmbed(string dashboardId)
    {
        var cookies = new CookieContainer();
        var handler = new HttpClientHandler { CookieContainer = cookies };
        var client = new HttpClient(handler)
        {
            BaseAddress = new Uri(SupersetBaseUrl)
        };

        // 1️⃣ Login
        var loginPayload = JsonSerializer.Serialize(new
        {
            username = SupersetUsername,
            password = SupersetPassword,
            provider = "db",
            refresh = true
        });

        var loginResponse = await client.PostAsync(
            "/api/v1/security/login",
            new StringContent(loginPayload, Encoding.UTF8, "application/json")
        );

        loginResponse.EnsureSuccessStatusCode();

        var loginJson = JsonDocument.Parse(await loginResponse.Content.ReadAsStringAsync());
        var accessToken = loginJson.RootElement.GetProperty("access_token").GetString();

        // 2️⃣ CSRF Token
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", accessToken);

        var csrfResponse = await client.GetAsync("/api/v1/security/csrf_token/");
        csrfResponse.EnsureSuccessStatusCode();

        var csrfJson = JsonDocument.Parse(await csrfResponse.Content.ReadAsStringAsync());
        var csrfToken = csrfJson.RootElement.GetProperty("result").GetString();

        // 3️⃣ Guest Token
        var guestPayload = JsonSerializer.Serialize(new
        {
            resources = new[]
            {
                new { type = "dashboard", id = dashboardId.ToString() }
            },
            rls = Array.Empty<object>(),
            //rls = new[]
            //{
            //    new { clause = "country IN ('Austria', 'Australia')" }
            //},
            user = new { username = "testuser" },
            ttl = 600
        });

        var guestRequest = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/v1/security/guest_token/"
        );
        guestRequest.Headers.Add("X-CSRFToken", csrfToken);
        guestRequest.Content = new StringContent(
            guestPayload, Encoding.UTF8, "application/json");

        var guestResponse = await client.SendAsync(guestRequest);
        guestResponse.EnsureSuccessStatusCode();

        var guestJson = JsonDocument.Parse(await guestResponse.Content.ReadAsStringAsync());
        var guestToken = guestJson.RootElement
            .GetProperty("token")
            .GetString();

        return Ok(new
        {
            embedUrl = $"{SupersetBaseUrl}/superset/dashboard/{dashboardId}/?standalone=1",
            guestToken,
            expiresIn = 600
        });
    }
}
