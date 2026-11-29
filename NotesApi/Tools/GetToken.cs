using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace NotesApi.Tools;

// `dotnet run -- token <email> <password> [name]`
// Off-camera helper: signs in to Neon Auth (signs up first if needed) and prints a JWT.
// In a real app your frontend does this with the Neon Auth client.
public static class GetToken
{
    public static async Task<int> RunAsync(string[] args)
    {
        args = args.Where(a => a != "branch").ToArray(); // `dotnet run -- token branch <email> <pw>`
        if (args.Length < 3)
        {
            Console.WriteLine("usage: dotnet run -- token [branch] <email> <password> [name]");
            return 1;
        }

        var authUrl = Environment.GetEnvironmentVariable("NEON_AUTH_BASE_URL")?.TrimEnd('/')
                      ?? throw new InvalidOperationException("NEON_AUTH_BASE_URL is not set");
        var origin = Environment.GetEnvironmentVariable("NEON_AUTH_ORIGIN") ?? "http://localhost:5080";
        string email = args[1], password = args[2], name = args.Length > 3 ? args[3] : email.Split('@')[0];

        var http = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer() });
        http.DefaultRequestHeaders.Add("Origin", origin);

        var signIn = await http.PostAsJsonAsync($"{authUrl}/sign-in/email", new { email, password });
        if (!signIn.IsSuccessStatusCode)
        {
            Console.WriteLine($"sign-in: {(int)signIn.StatusCode} -> trying sign-up");
            var signUp = await http.PostAsJsonAsync($"{authUrl}/sign-up/email", new { email, password, name });
            if (!signUp.IsSuccessStatusCode)
            {
                Console.WriteLine($"sign-up failed: {(int)signUp.StatusCode} {await signUp.Content.ReadAsStringAsync()}");
                return 1;
            }
        }

        var tokenResponse = await http.GetAsync($"{authUrl}/token");
        var body = await tokenResponse.Content.ReadAsStringAsync();
        if (!tokenResponse.IsSuccessStatusCode)
        {
            Console.WriteLine($"token failed: {(int)tokenResponse.StatusCode} {body}");
            return 1;
        }

        var token = JsonDocument.Parse(body).RootElement.GetProperty("token").GetString();
        Console.WriteLine(token);
        return 0;
    }
}
