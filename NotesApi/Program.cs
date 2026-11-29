using System.ClientModel;
using DotNetEnv;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using OpenAI;
using NotesApi.Auth;
using NotesApi.Data;
using NotesApi.Docs;
using NotesApi.Endpoints;
using NotesApi.Storage;
using NotesApi.Tools;

// Neon's .env - copied from the Console as-is (`dotnet run -- branch` uses .env.branch)
var envFile = args.Contains("branch") ? ".env.branch" : ".env";
Env.TraversePath().Load(envFile);
Console.WriteLine($"[env] loaded {envFile}");

// Off-camera helpers
if (args is ["token", ..]) return await GetToken.RunAsync(args);
if (args is ["selftest", ..]) return await SelfTest.RunAsync();

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// 1. Postgres on Neon - the POOLED connection string (host has "-pooler")
builder.Services.AddDbContext<NotesDb>(o =>
    o.UseNpgsql(NeonConnectionString.Pooled()));

// 2. Neon Auth (Managed Better Auth) - validate the JWT the frontend gets
var noAuth = args.Contains("no-auth");           // stage: chapter 2, before auth exists
if (!noAuth)
{
    var authUrl = config["NEON_AUTH_BASE_URL"]!.TrimEnd('/');
    if (args.Contains("naive-auth"))
        builder.Services.AddNeonJwtNaive(authUrl);   // stage: the 401
    else
        builder.Services.AddNeonJwt(authUrl);        // stage: the EdDSA fix
}
builder.Services.AddAuthentication();
builder.Services.AddAuthorization();

// 3. Neon Object Storage - S3-compatible, so the regular AWS SDK
builder.Services.AddSingleton<Attachments>();

// 4. Neon AI Gateway - OpenAI-compatible, so it's just an IChatClient
builder.Services.AddSingleton<IChatClient>(
    new OpenAIClient(
            new ApiKeyCredential(config["NEON_AI_GATEWAY_TOKEN"]!),
            new OpenAIClientOptions { Endpoint = new Uri($"{config["NEON_AI_GATEWAY_BASE_URL"]}/v1") })
        .GetChatClient(config["NEON_AI_MODEL"] ?? "gpt-5-mini")
        .AsIChatClient());

builder.Services.AddApiDocs(); // off camera: Scalar UI at /scalar

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => "NotesApi on Neon");
app.MapApiDocs();
app.MapNotes(requireAuth: !noAuth);

app.Run();
return 0;
