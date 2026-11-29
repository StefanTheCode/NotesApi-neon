using Microsoft.EntityFrameworkCore;
using NotesApi.Data;
using NotesApi.Endpoints;

namespace NotesApi.Tests;

public class NotesTests(NeonBranchFixture neon) : IClassFixture<NeonBranchFixture>
{
    [Fact]
    public async Task Branch_starts_with_production_data()
    {
        await using var db = neon.CreateDb();

        // The branch started as a copy of production - real rows, not seed data
        var notes = await db.Notes.Where(n => n.UserId != "test-user").ToListAsync();

        Assert.NotEmpty(notes);
    }

    [Fact]
    public async Task Postgres_rejects_a_title_over_200_chars()
    {
        await using var db = neon.CreateDb();
        db.Notes.Add(NewNote("test-user", new string('x', 300)));

        // Real Postgres enforces varchar(200). The InMemory provider would happily save it.
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Reset_from_parent_brings_the_data_back()
    {
        await using (var db = neon.CreateDb())
        {
            await db.Notes.ExecuteDeleteAsync();            // a "cleanup job" gone wrong
            Assert.Equal(0, await db.Notes.CountAsync());
        }

        await neon.ResetAsync();                            // one API call

        await using (var db = neon.CreateDb())
            Assert.NotEqual(0, await db.Notes.CountAsync());
    }

    internal static Note NewNote(string user, string title, int minutesAgo = 0) => new()
    {
        Id = Guid.NewGuid(),
        UserId = user,
        Title = title,
        Content = "test",
        CreatedAt = DateTime.UtcNow.AddMinutes(-minutesAgo)
    };
}

// The trade-off from the video, as a test: this PASSES - and that's the problem.
public class InMemoryProviderTests
{
    [Fact]
    public async Task InMemory_happily_saves_a_300_char_title()
    {
        await using var db = new NotesDb(new DbContextOptionsBuilder<NotesDb>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        db.Notes.Add(NotesTests.NewNote("test-user", new string('x', 300)));
        await db.SaveChangesAsync();                       // no varchar(200), no error

        Assert.Equal(1, await db.Notes.CountAsync());
    }
}
