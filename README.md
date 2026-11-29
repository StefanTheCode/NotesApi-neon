# NotesApi on Neon - every pull request gets its own backend

Companion code for the TheCodeMan.NET video **"Every Pull Request Gets Its Own Backend - Neon Branching for .NET"** (video 2 of the Neon series).

- `NotesApi/` - the .NET 10 API from video 1 (Postgres + EF Core, Neon Auth, Object Storage, AI Gateway)
- `.github/workflows/neon-branch-per-pr.yml` - a Neon branch per PR -> EF Core migrations -> schema diff comment -> integration tests -> branch deleted on close
- `NotesApi.Tests/` - xUnit fixture that creates a fresh Neon branch per test run (Neon API), migrates, runs tests on real Postgres, resets from parent, deletes

## Setup
1. Neon Console -> **Integrations -> GitHub -> Add** -> pick this repo. It adds the `NEON_API_KEY` secret and the `NEON_PROJECT_ID` variable.
2. Your default branch must be called `production` (or change `parent_branch` / `NEON_PARENT_BRANCH`).
3. Open a PR (try `feature/pinned-notes`) and watch the Actions tab + the Neon Console.

## Run the tests locally
```bash
cp .env.test.example .env.test   # fill NEON_API_KEY + NEON_PROJECT_ID
dotnet test
```

## Run the API locally
Copy Neon's `.env` into `NotesApi/` (see `NotesApi/.env.example`), then `dotnet run --project NotesApi` and open `/scalar`.
