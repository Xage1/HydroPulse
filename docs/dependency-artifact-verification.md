# Dependency artifact verification

On 2026-12-16, artifact 16715376894 was downloaded and its ZIP CRC checks passed. All six lock files parse as JSON and target net9.0. At validation branch commit e5bfd5eee9dbb626895f59c67304dace795cd921, five Git blob identifiers match the original artifact exactly. The test-project lock blob differs (artifact ee82780a4390745b268c70d60371be8ca0ea1257; branch 5e1a9c805463bc65da20f0f9fe3e57f985c1c17f); do not overwrite it until the difference is reconciled. Directory.Build.props already defaults RestoreLockedMode to true. This inspection is not a fresh restore or regression test.

Reproduce with `dotnet restore HydroPulse.sln --locked-mode`, then `dotnet test HydroPulse.sln --no-restore`. Keep the .NET 10 migration isolated until its generated locks and framework changes pass the same checks.
