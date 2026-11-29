using Npgsql;

namespace NotesApi.Data;

// Neon gives you URLs:  postgresql://user:pass@host/db?sslmode=require&channel_binding=require
// Npgsql wants:         Host=...;Database=...;Username=...;Password=...;SSL Mode=Require;Channel Binding=Require
public static class NeonConnectionString
{
    public static string FromUrl(string url)
    {
        var uri = new Uri(url);
        var userInfo = uri.UserInfo.Split(':', 2);
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);

        var csb = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = uri.AbsolutePath.TrimStart('/'),
            Username = Uri.UnescapeDataString(userInfo[0]),
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : null,
            SslMode = SslMode.Require
        };

        if (string.Equals(query["channel_binding"], "require", StringComparison.OrdinalIgnoreCase))
            csb.ChannelBinding = ChannelBinding.Require;

        return csb.ConnectionString;
    }

    // POOLED (host has "-pooler") -> the API
    public static string Pooled() => Resolve("ConnectionStrings__Default", "DATABASE_URL_POOLED");

    // DIRECT -> dotnet ef migrations and anything session-based
    public static string Direct() => Resolve("ConnectionStrings__Migrations", "DATABASE_URL");

    private static string Resolve(string overrideVar, string neonVar)
    {
        var explicitCs = Environment.GetEnvironmentVariable(overrideVar);
        if (!string.IsNullOrWhiteSpace(explicitCs)) return explicitCs;

        var url = Environment.GetEnvironmentVariable(neonVar)
                  ?? throw new InvalidOperationException($"{neonVar} is not set - copy Neon's .env into the project folder");
        return FromUrl(url);
    }
}
