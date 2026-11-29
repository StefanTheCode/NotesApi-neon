using DotNetEnv;
using Microsoft.EntityFrameworkCore;
using NotesApi.Data;

namespace NotesApi.Tests;

// One fresh Neon branch per test run:
//   create (copy of production, real data) -> migrate -> run tests -> delete
public sealed class NeonBranchFixture : IAsyncLifetime
{
    private NeonApi _neon = null!;
    private string _parentId = "";
    public string BranchId { get; private set; } = "";
    public string BranchName { get; } = $"test/run-{DateTime.UtcNow:yyyyMMdd-HHmmss}";
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        Env.TraversePath().Load(".env.test");   // locally: NEON_API_KEY + NEON_PROJECT_ID; in CI: GitHub secrets
        _neon = new NeonApi(
            Environment.GetEnvironmentVariable("NEON_API_KEY") ?? throw new InvalidOperationException("NEON_API_KEY is not set"),
            Environment.GetEnvironmentVariable("NEON_PROJECT_ID") ?? throw new InvalidOperationException("NEON_PROJECT_ID is not set"),
            Environment.GetEnvironmentVariable("NEON_API_HOST"));

        _parentId = await _neon.GetBranchIdAsync(Environment.GetEnvironmentVariable("NEON_PARENT_BRANCH") ?? "production");

        // 1. Branch - a copy-on-write clone, ready in seconds. Expires in 1h if a run crashes.
        BranchId = await _neon.CreateBranchAsync(BranchName, _parentId, TimeSpan.FromHours(1));

        // 2. Connection string for THIS branch only
        _connectionString = NeonConnectionString.FromUrl(await _neon.GetConnectionUriAsync(BranchId));

        // 3. Migrations from this PR run against real Postgres + real data
        await MigrateAsync();
    }

    public NotesDb CreateDb() =>
        new(new DbContextOptionsBuilder<NotesDb>().UseNpgsql(_connectionString).Options);

    // Back to the parent's data (and schema) - then re-apply this PR's migrations
    public async Task ResetAsync()
    {
        await _neon.ResetFromParentAsync(BranchId, _parentId);
        Npgsql.NpgsqlConnection.ClearAllPools();   // old connections point at the pre-reset state
        await MigrateAsync();
    }

    private async Task MigrateAsync()
    {
        await using var db = CreateDb();
        await db.Database.MigrateAsync();
    }

    // 4. Gone. Nothing left behind, nothing to clean up by hand.
    public async Task DisposeAsync()
    {
        if (BranchId != "") await _neon.DeleteBranchAsync(BranchId);
        _neon.Dispose();
    }
}
