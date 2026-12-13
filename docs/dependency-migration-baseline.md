# Dependency and runtime migration baseline

Recorded 2026-12-14 from engineering commit `3a0160667f40bc9c91a5ab58814f1412b38b1c03`. [Baseline CI](https://github.com/Xage1/HydroPulse/actions/runs/49116958382) reports success; this is not a fresh dependency audit.

All six solution projects target `net9.0`; `global.json` pins SDK `9.0.321`, with roll-forward disabled and prereleases excluded.

| Project | Direct NuGet references (declared versions) |
|---|---|
| Domain | None |
| Application | None |
| Infrastructure | Microsoft.EntityFrameworkCore 9.0.0; Microsoft.EntityFrameworkCore.Relational 9.0.0; Npgsql.EntityFrameworkCore.PostgreSQL 9.0.0 |
| API | Microsoft.AspNetCore.OpenApi 9.0.22; Microsoft.EntityFrameworkCore.Design 9.0.0; Swashbuckle.AspNetCore 7.2.0 |
| Domain.Tests | coverlet.collector 6.0.2; Microsoft.NET.Test.Sdk 17.12.0; xunit 2.9.2; xunit.runner.visualstudio 2.8.2 |
| ScenarioRunner | None |

Declared versions are not a resolved dependency graph or evidence of vulnerability status. In particular, EF runtime, relational, design and PostgreSQL provider compatibility must be checked together.

## Proposed acceptance sequence

1. On a dedicated migration branch, capture `dotnet --info`, `dotnet restore HydroPulse.sln`, `dotnet list HydroPulse.sln package --include-transitive`, `dotnet list HydroPulse.sln package --vulnerable --include-transitive` and `dotnet list HydroPulse.sln package --outdated`. Preserve output as CI evidence; do not interpret failed feed access as a clean audit.
2. Generate lock files using `dotnet restore HydroPulse.sln --use-lock-file`; review and commit actual generated files, then verify `dotnet restore HydroPulse.sln --locked-mode` on a clean checkout. Do not hand-author resolved hashes.
3. Verify supported .NET 10 SDK patch and package compatibility from Microsoft and provider release metadata. Update SDK pin, all target frameworks, Docker SDK/runtime images and CI setup coherently. Review EF/Npgsql breaking changes before changing versions; avoid unrelated package upgrades.
4. Regenerate lock files intentionally after migration. Run locked restore, Release build and full tests. Compare scenario outputs against the pre-migration baseline with existing numerical tolerances; inspect API startup, OpenAPI, PostgreSQL persistence and container build separately. Record failures and unexecuted checks.
5. Keep migration isolated until all gates pass; no merge into main without approval. No scientific parameters or methodology changes belong in this migration.

## Evidence status

Inventory inspected directly from six project files and global.json. Commands above are proposed, not executed in this record. Transitive graph, vulnerability findings, lock generation, target SDK patch and migration tests remain pending. No claim of physical validation or certification follows from software CI.
