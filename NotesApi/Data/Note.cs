namespace NotesApi.Data;

public class Note
{
    public Guid Id { get; set; }
    public string UserId { get; set; } = "";        // "sub" claim from the Neon Auth JWT
    public string Title { get; set; } = "";
    public string Content { get; set; } = "";
    public string? AttachmentKey { get; set; }      // object key in Neon Object Storage
    public DateTime CreatedAt { get; set; }
}
