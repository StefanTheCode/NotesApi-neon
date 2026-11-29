using Microsoft.EntityFrameworkCore;

namespace NotesApi.Data;

public class NotesDb(DbContextOptions<NotesDb> options) : DbContext(options)
{
    public DbSet<Note> Notes => Set<Note>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Note>(n =>
        {
            n.ToTable("notes");
            n.Property(x => x.Title).HasMaxLength(200);
            n.HasIndex(x => x.UserId);
        });
    }
}
