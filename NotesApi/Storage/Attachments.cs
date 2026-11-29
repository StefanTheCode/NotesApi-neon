using Amazon.S3;
using Amazon.S3.Model;

namespace NotesApi.Storage;

// Neon Object Storage is S3-compatible: regular AWS SDK, Neon endpoint + Neon credentials.
// No Amazon account involved - the AWS_* variables come from Neon.
public class Attachments(IConfiguration config)
{
    private readonly string _bucket = config["S3_BUCKET"] ?? "attachments";

    private readonly AmazonS3Client _s3 = new(
        config["AWS_ACCESS_KEY_ID"],
        config["AWS_SECRET_ACCESS_KEY"],
        new AmazonS3Config
        {
            ServiceURL = config["AWS_ENDPOINT_URL_S3"],
            AuthenticationRegion = config["AWS_REGION"],
            ForcePathStyle = true
        });

    public async Task<string> UploadAsync(string userId, Guid noteId, IFormFile file)
    {
        var key = $"{userId}/{noteId}/{file.FileName}";

        // Buffer the upload so the SDK can sign a normal (non-chunked) request
        using var body = new MemoryStream();
        await file.CopyToAsync(body);
        body.Position = 0;

        await _s3.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _bucket,
            Key = key,
            InputStream = body,
            ContentType = file.ContentType,
            UseChunkEncoding = false
        });

        return key;
    }

    public async Task<(Stream Body, string ContentType)> DownloadAsync(string key)
    {
        var obj = await _s3.GetObjectAsync(_bucket, key);
        return (obj.ResponseStream, obj.Headers.ContentType ?? "application/octet-stream");
    }
}
