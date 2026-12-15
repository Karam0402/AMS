using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Ams.IntegrationTests;

internal static class ApiClient
{
    public static async Task<JsonElement> ReadEnvelopeAsync(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>());

    public static Task<HttpResponseMessage> LoginAsync(this HttpClient client, string tenant, string user, string password, string? correlationId = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new { tenantCode = tenant, userName = user, password }),
        };
        if (correlationId is not null)
        {
            request.Headers.Add("X-Correlation-Id", correlationId);
        }

        return client.SendAsync(request);
    }

    public static async Task<(string Access, string Refresh)> SignInAsync(this HttpClient client, string tenant, string user, string password)
    {
        var response = await client.LoginAsync(tenant, user, password);
        response.EnsureSuccessStatusCode();
        var data = (await response.ReadEnvelopeAsync()).GetProperty("data");
        return (data.GetProperty("accessToken").GetString()!, data.GetProperty("refreshToken").GetString()!);
    }

    public static HttpClient WithToken(this HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static string ErrorCode(this JsonElement envelope) =>
        envelope.GetProperty("errors")[0].GetProperty("code").GetString()!;
}
