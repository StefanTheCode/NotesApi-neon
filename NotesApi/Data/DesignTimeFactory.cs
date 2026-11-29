using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using DotNetEnv;

namespace NotesApi.Data;

// Used ONLY by `dotnet ef`. Migrations must use the DIRECT (non-pooled) connection,
// because dotnet ef doesn't work through the PgBouncer pooler.
public class DesignTimeFactory : IDesignTimeDbContextFactory<NotesDb>
{
    public NotesDb CreateDbContext(string[] args)
    {
        Env.TraversePath().Load(); // Neon's .env
        var direct = NeonConnectionString.Direct(); // DATABASE_URL (no "-pooler")

        return new NotesDb(new DbContextOptionsBuilder<NotesDb>()
            .UseNpgsql(direct)
            .Options);
    }
}
