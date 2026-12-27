# Contributing to ReverseCompiler

Contributions are welcome. Before opening a pull request, please review the requirements below.

## 1. Contributor License Agreement

All contributions require agreement to the [Contributor License Agreement](CLA.md). You retain copyright to your code and grant the maintainer the right to distribute and re-license it (including dual-licensing alongside AGPL-3.0). Confirm your agreement via the checkbox in the pull request template.

## 2. Clean-Room & Publishing Rules

ReverseCompiler is a clean-room implementation. Never commit:

- Proprietary compiler binaries, decompiled compiler code, or code copied/translated from external decompilations.
- Game binaries, PDBs, known sources, or anything under `local/` or `runs/`.
- Decompiler-generated identifiers or pasted decompiler output in code or documentation.

See `docs/PUBLISHING.md` for the full checklist.

## 3. Code & Verification

- Shared harness and base library live in `src/`.
- Compiler-version-specific forward models, reverse lifters, scripts, docs, and tables live under `compilers/<version>/` (baseline: `compilers/msvc2012/`).
- Build with `dotnet build src` (or `dotnet publish src` for `bin/rc.exe`).
- Every new compiler rule should reference the compiler routine and address it models/inverts in plain English and be verified against the real compiler (`rc prove`).
