using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace NotesApi.Tests;

// A tiny client for the 5 Neon API calls the tests need.
// There is no official C# SDK, but the API is plain REST: https://api-docs.neon.tech
public sealed class NeonApi : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _projectId;

    public NeonApi(string apiKey, string projectId, string? apiHost = null)
    {
        _projectId = projectId;
        _http = new HttpClient { BaseAddress = new Uri((apiHost ?? "https://console.neon.tech/api/v2").TrimEnd('/') + "/") };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    // GET /projects/{id}/branches -> find the parent ("production") by name
    public async Task<string> GetBranchIdAsync(string name)
    {
        var json = await _http.GetFromJsonAsync<JsonElement>($"projects/{_projectId}/branches");
        foreach (var b in json.GetProperty("branches").EnumerateArray())
            if (b.GetProperty("name").GetString() == name)
                return b.GetProperty("id").GetString()!;
        throw new InvalidOperationException($"Neon branch '{name}' not found");
    }

    // POST /projects/{id}/branches - copy-on-write branch + a compute endpoint, expires as a safety net
    public async Task<string> CreateBranchAsync(string name, string parentId, TimeSpan expiresIn)
    {
        var body = new
        {
            branch = new { name, parent_id = parentId, expires_at = DateTime.UtcNow.Add(expiresIn).ToString("yyyy-MM-ddTHH:mm:ssZ") },
            endpoints = new[] { new { type = "read_write" } }
        };
        var json = await SendAsync(HttpMethod.Post, $"projects/{_projectId}/branches", body);
        await WaitForOperationsAsync(json);
        return json.GetProperty("branch").GetProperty("id").GetString()!;
    }

    // GET /projects/{id}/connection_uri - the DIRECT (non-pooled) URL, because tests run migrations
    public async Task<string> GetConnectionUriAsync(string branchId, string database = "neondb", string role = "neondb_owner")
    {
        var json = await _http.GetFromJsonAsync<JsonElement>(
            $"projects/{_projectId}/connection_uri?branch_id={branchId}&database_name={database}&role_name={role}&pooled=false");
        return json.GetProperty("uri").GetString()!;
    }

    // POST /projects/{id}/branches/{branch}/restore - "Reset from parent"
    public async Task ResetFromParentAsync(string branchId, string parentId)
    {
        var json = await SendAsync(HttpMethod.Post, $"projects/{_projectId}/branches/{branchId}/restore", new { source_branch_id = parentId });
        await WaitForOperationsAsync(json);
    }

    // DELETE /projects/{id}/branches/{branch}
    public async Task DeleteBranchAsync(string branchId)
    {
        using var res = await _http.DeleteAsync($"projects/{_projectId}/branches/{branchId}");
        if (!res.IsSuccessStatusCode && (int)res.StatusCode != 404)
            throw new HttpRequestException($"Delete branch failed: {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
    }

    private async Task<JsonElement> SendAsync(HttpMethod method, string url, object body)
    {
        var content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
        using var res = await _http.SendAsync(new HttpRequestMessage(method, url) { Content = content });
        var text = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode) throw new HttpRequestException($"{method} {url} -> {(int)res.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    // Branch create / restore are async on Neon's side: poll every operation until it's finished
    private async Task WaitForOperationsAsync(JsonElement response)
    {
        if (!response.TryGetProperty("operations", out var ops)) return;
        foreach (var op in ops.EnumerateArray())
        {
            var id = op.GetProperty("id").GetString();
            for (var i = 0; i < 120; i++)
            {
                var json = await _http.GetFromJsonAsync<JsonElement>($"projects/{_projectId}/operations/{id}");
                var status = json.GetProperty("operation").GetProperty("status").GetString();
                if (status is "finished" or "skipped") break;
                if (status is "failed" or "cancelled") throw new InvalidOperationException($"Neon operation {id} {status}");
                await Task.Delay(500);
            }
        }
    }

    public void Dispose() => _http.Dispose();
}
