# GitHub and future deployment preparation

This repository is prepared for a future manual deployment. Nothing here creates a hosting service, deploys code, pushes Git, or applies a migration. The backend and frontend are separate Git repositories in sibling folders, so they need separate pushes and CI runs.

## Architecture

The ASP.NET Core 10 API is a modular monolith with Clean Architecture project boundaries. PostgreSQL and pgvector hold account, chat, document, semantic index, workflow, approval, and evaluation data. The separately published MCP stdio server is launched as a child process by the API when MCP is enabled. The pinned ONNX model and tokenizer are shipped in the container image. Vercel should serve the Vue/Vite frontend and proxy `/api` to Render so browser calls and refresh cookies are same-origin.

## Local setup

1. Install the .NET 10 SDK and Node.js compatible with the Vite project.
2. Copy `appsettings.example.json` to a local-only config file or use .NET User Secrets for credentials. Do not put real values in the example or commit a local settings file.
3. Set `ConnectionStrings:DefaultConnection`, `Jwt:Issuer`, `Jwt:Audience`, and `Jwt:SigningKey`. The signing key must contain at least 32 UTF-8 bytes. Use a disposable development database for migrations.
4. Set `ChatProvider:Mode` to `Groq` and provide `Groq:ApiKey` and `Groq:Model` only if you intend to call Groq. `Mock` is the safe default for local tests.
5. Fetch the model with `./scripts/get-embedding-model.ps1` on Windows when local indexing or semantic search is needed.
6. Start the API from `src/LearnHubAI.Api` and the frontend with `npm ci` then `npm run dev` in the frontend repository.

## GitHub push steps

Check each repository with `git status --short --ignored` and inspect filenames, not secret contents. The root ignore files exclude `.env*` (except safe examples), User Secrets JSON, build output, IDE state, local logs, certificates, and model binaries. Ignore rules do not remove files from Git history. The backend currently has no commits and no tracked files; the frontend also has no commits and no tracked files. Before the first push, review every staged filename and diff, confirm `.env` and local settings are absent, and stage only source, migrations, lockfiles, safe examples, and documentation. Configure each repository's GitHub remote, then push using your normal Git workflow; this document does not run those commands.

If credentials were ever committed or shared, revoke/rotate them first. History cleanup is a separate deliberate operation and is not performed automatically here.

## Future Render configuration

Create a Render Web Service later using the backend repository and its root `Dockerfile`. Render provides `PORT`; the API validates it and listens on `0.0.0.0`. `/health` is a lightweight liveness check. `/health/ready` tries PostgreSQL with a two-second bound and should be used as readiness only after database access and migrations are configured. Startup does not apply migrations.

Set these environment variables in Render's private environment settings:

| Variable | Purpose |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | Set to `Production`. |
| `ConnectionStrings__DefaultConnection` | Supabase PostgreSQL Npgsql connection string; include required SSL settings. Never put this in frontend config. |
| `Jwt__Issuer`, `Jwt__Audience`, `Jwt__SigningKey` | JWT validation and signing; signing key must be at least 32 UTF-8 bytes. |
| `ChatProvider__Mode` | `Groq` for hosted model calls or `Mock` for no-provider smoke tests. |
| `Groq__ApiKey`, `Groq__Model` | Groq credentials/model when mode is `Groq`; optional `Groq__BaseUrl`, `Groq__MaxRetries`, `Groq__MaxRetryDelaySeconds` have code defaults. |
| `Cors__Origins__0` | Exact deployed frontend origin, such as the actual Vercel project origin. Add further origins as `Cors__Origins__1`, etc. Do not use `*`; credentials are enabled. |
| `Documents__MaxFileBytes`, `Documents__MaxPages`, `Documents__MaxExtractedCharacters`, `Documents__MaxConcurrentExtractions`, `Documents__MaxListItems` | Upload and extraction bounds. Defaults are in `appsettings.example.json`. |
| `Semantic__ModelId`, `Semantic__ModelPath`, `Semantic__TokenizerPath` and other `Semantic__*` options | ONNX model identity, image path, and indexing/retrieval bounds. The image contains the pinned files at paths matching the defaults. |
| `Mcp__Enabled`, `Mcp__Command`, `Mcp__ServerAssembly`, `Mcp__TimeoutSeconds` | MCP is off by default. To enable in the container, use `true`, `dotnet`, `/app/mcp/LearnHubAI.McpServer.dll`, and a timeout from 1 to 30 seconds. The process does not inherit the API's environment secrets. |
| `Workflows__*`, `Evaluations__*` | Bounded workflow/evaluation settings; see `appsettings.example.json`. |

There are no cookie environment settings in the current code. In production the refresh cookie is HttpOnly, Secure, SameSite=Strict, and scoped to `/api/auth`; the antiforgery cookie/token and `X-CSRF-TOKEN` checks protect login, refresh, and logout. The same-origin Vercel rewrite is important because a direct browser connection from `*.vercel.app` to `*.onrender.com` is cross-site and can prevent Strict refresh cookies from being sent. CORS is not a substitute for CSRF protection.

The app does not consume forwarded headers. It does not use forwarded host/proto values to make security decisions, and production refresh cookies are always Secure. Keep Render's proxy boundary in front of the app and do not enable trust in arbitrary client-supplied forwarded headers. If future HTTPS redirects or scheme-sensitive logic are added, configure a narrowly trusted proxy list first.

Free tiers can sleep, have cold starts, and impose resource limits. The ONNX image increases build and cold-start size. Render's ephemeral filesystem is not durable; current document ingestion persists extracted text in PostgreSQL and does not retain original uploads. Supabase connection capacity and Groq quota can also constrain concurrent use.

## Future Vercel configuration

The frontend repository will use `vercel.json` to route `/api/*` to the actual Render origin and leave SPA routes/static assets to Vercel. Before deployment, replace the explicit `REPLACE_WITH_RENDER_HOST` placeholder in that file with the host copied from the real Render service, keeping `/api/:path*` in the destination. This placeholder is intentionally not a working backend URL. Do not set a production `VITE_API_BASE_URL`; an empty value makes the browser use same-origin `/api`. Local development keeps `VITE_API_BASE_URL=http://localhost:5080` in the ignored `.env` file. Never put JWT keys, Groq keys, or database credentials in any `VITE_` variable.

The shared frontend API-base helper keeps the localhost default when `VITE_API_BASE_URL` is unset and accepts an explicit empty value for same-origin production requests. The API client, auth service, CSRF requests, and SSE calls all use that shared value; a regression test covers unset, empty, and local URL cases.

## Supabase migration review

The image and application startup do not apply migrations. Review migration SQL and confirm the target project before running `dotnet ef database update --project src/LearnHubAI.Infrastructure --startup-project src/LearnHubAI.Api` with `ConnectionStrings__DefaultConnection` configured only in the operator's environment/User Secrets. Use the correct Supabase pooler/direct endpoint and SSL configuration from the project dashboard. Back up or otherwise protect important data and test the migration on a separate database first. Do not run this against production as part of CI. Keep a reviewed forward migration or database restore plan; do not assume an automatic rollback is safe.

## MCP and ONNX deployment

The Docker build publishes both the API and MCP server. MCP remains disabled unless `Mcp__Enabled=true`; its command and absolute assembly path must match the table above. The stdio server writes protocol messages to stdout, so do not add console banners there. The child process is configured not to inherit API environment variables. The model is the Apache-2.0 `sentence-transformers/all-MiniLM-L6-v2` revision `1110a243fdf4706b3f48f1d95db1a4f5529b4d41`; Docker and the local PowerShell downloader verify fixed SHA-256 hashes before use. See `models/README.md`.

## Authentication and streaming verification

After a manual deployment, check `/health` and `/health/ready`; register/login; verify the browser sees only the HttpOnly refresh cookie; verify CSRF-protected login/refresh/logout; confirm user-owned conversations and documents remain inaccessible to another account; and exercise chat SSE and document chat through the Vercel `/api` rewrite. Confirm cancellation stops a stream, upload bounds and rate limits behave as intended, and workflow actions still require explicit approval. Avoid putting bearer tokens, document contents, or provider keys in logs/screenshots.

## CI and troubleshooting

The backend workflow restores, builds, tests, exercises the explicitly isolated local PostgreSQL integration test, and builds the image. The frontend repository has a separate workflow. Neither workflow deploys or accesses live accounts. The Docker image downloads model files during build, so a missing model download or checksum mismatch should fail the image build rather than make semantic search silently unavailable.

- `401` during auth: verify the JWT values and browser cookie/CSRF flow.
- `503` readiness: verify Supabase host, credentials, SSL, and that reviewed migrations were manually applied.
- `502` or failed SSE on Vercel: verify the rewrite target and Render service health; do not change the browser URL to a made-up host.
- MCP unavailable: confirm MCP is enabled and its absolute assembly path matches the image path.
- Semantic search unavailable: confirm the model files were fetched, hashes passed, and database vector migrations were applied.

## Rollback

For an app-only regression, redeploy the last known-good Render image/commit through Render's dashboard. For a database change, inspect the exact migration and data effects first; prefer a new corrective migration or a verified database restore over an automatic `Down` migration. Restore the previous Vercel deployment independently. Confirm API/schema compatibility before rolling back only one side.
