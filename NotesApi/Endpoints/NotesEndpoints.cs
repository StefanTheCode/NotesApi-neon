using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using NotesApi.Data;
using NotesApi.Storage;

namespace NotesApi.Endpoints;

public record CreateNote(string Title, string Content);
public record AskRequest(string Question);

public static class NotesQueries
{
    // Pinned notes first, then newest first
    public static IQueryable<Note> ForUser(NotesDb db, string userId) =>
        db.Notes
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.IsPinned)
            .ThenByDescending(n => n.CreatedAt);
}

public static class NotesEndpoints
{
    // "sub" from the Neon JWT. In the no-auth stage (chapter 2) everyone is the same anonymous user.
    private static string UserId(ClaimsPrincipal user) => user.FindFirstValue("sub") ?? "anonymous";

    public static void MapNotes(this WebApplication app, bool requireAuth)
    {
        var notes = app.MapGroup("/notes");
        if (requireAuth) notes.RequireAuthorization();

        // Every query is filtered by the "sub" claim -> each user sees only their own notes
        notes.MapGet("/", async (NotesDb db, ClaimsPrincipal user) =>
            await NotesQueries.ForUser(db, UserId(user)).ToListAsync());

        // PR #1: pin / unpin a note
        notes.MapPatch("/{id:guid}/pin", async (Guid id, NotesDb db, ClaimsPrincipal user) =>
        {
            var note = await db.Notes.SingleOrDefaultAsync(n => n.Id == id && n.UserId == UserId(user));
            if (note is null) return Results.NotFound();

            note.IsPinned = !note.IsPinned;
            await db.SaveChangesAsync();
            return Results.Ok(note);
        });

        notes.MapPost("/", async (CreateNote req, NotesDb db, ClaimsPrincipal user) =>
        {
            var note = new Note
            {
                Id = Guid.NewGuid(),
                UserId = UserId(user),
                Title = req.Title,
                Content = req.Content,
                CreatedAt = DateTime.UtcNow
            };
            db.Notes.Add(note);
            await db.SaveChangesAsync();
            return Results.Created($"/notes/{note.Id}", note);
        });

        // Attach a file -> Neon Object Storage (S3-compatible)
        notes.MapPost("/{id:guid}/attachment", async (Guid id, IFormFile file, NotesDb db, Attachments files, ClaimsPrincipal user) =>
        {
            var note = await db.Notes.SingleOrDefaultAsync(n => n.Id == id && n.UserId == UserId(user));
            if (note is null) return Results.NotFound();

            note.AttachmentKey = await files.UploadAsync(note.UserId, note.Id, file);
            await db.SaveChangesAsync();
            return Results.Ok(note);
        }).DisableAntiforgery();

        notes.MapGet("/{id:guid}/attachment", async (Guid id, NotesDb db, Attachments files, ClaimsPrincipal user) =>
        {
            var note = await db.Notes.SingleOrDefaultAsync(n => n.Id == id && n.UserId == UserId(user));
            if (note?.AttachmentKey is null) return Results.NotFound();

            var (body, contentType) = await files.DownloadAsync(note.AttachmentKey);
            return Results.Stream(body, contentType, Path.GetFileName(note.AttachmentKey));
        });

        // "Something terrible" for the branching demo: delete all of MY notes
        notes.MapDelete("/", async (NotesDb db, ClaimsPrincipal user) =>
        {
            var deleted = await db.Notes.Where(n => n.UserId == UserId(user)).ExecuteDeleteAsync();
            return Results.Ok(new { deleted });
        });

        // "Ask my notes" -> Neon AI Gateway through IChatClient
        var ask = app.MapPost("/ask", async (AskRequest req, NotesDb db, IChatClient chat, ClaimsPrincipal user) =>
        {
            var myNotes = await db.Notes
                .Where(n => n.UserId == UserId(user))
                .OrderByDescending(n => n.CreatedAt)
                .Take(20)
                .Select(n => $"- {n.Title}: {n.Content}")
                .ToListAsync();

            try
            {
                var response = await chat.GetResponseAsync(
                [
                    new(ChatRole.System, "Answer only from the user's notes. If the notes don't say, say you don't know."),
                    new(ChatRole.User, $"My notes:\n{string.Join('\n', myNotes)}\n\nQuestion: {req.Question}")
                ]);

                return Results.Ok(new { answer = response.Text });
            }
            catch (System.ClientModel.ClientResultException ex)
            {
                // e.g. 402/403 on the Free plan - the AI Gateway needs Launch or Scale + credits
                return Results.Problem($"AI Gateway returned {ex.Status}: {ex.Message}", statusCode: 502);
            }
        });
        if (requireAuth) ask.RequireAuthorization();

        app.MapGet("/me", (ClaimsPrincipal user) => new
        {
            sub = user.FindFirstValue("sub"),
            email = user.FindFirstValue("email")
        }).RequireAuthorization();
    }
}
